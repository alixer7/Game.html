// Luma's on-device language model: a thin, single-conversation engine over llama.cpp.
//
// One model, one sequence. The tokens already in memory are kept between calls, and a new prompt
// reuses the part it shares with the previous one (Luma's instructions and tool list stay the same
// from request to request, so usually only the new words are read). What was read can be saved to a
// file, so the instructions are not read again after a restart.
//
// Prompts mark the text that came from outside (the user, screens, messages) with CONTENT_START
// and CONTENT_END. Inside the marks, a model's control words such as <|im_start|> are read as plain
// text, so nothing Luma reads can pose as her instructions.
//
// All functions except cancel() must be called from one thread at a time.
#pragma once

#include <atomic>
#include <cstdint>
#include <functional>
#include <memory>
#include <string>
#include <utility>
#include <vector>

struct llama_model;
struct llama_context;
struct llama_vocab;
struct ggml_threadpool;

namespace luma {

constexpr char CONTENT_START = '\x01';
constexpr char CONTENT_END = '\x02';

struct LoadOptions {
    int fd = -1;              // an open, readable model file (GGUF); load() closes it
    int n_ctx = 4096;
    int n_threads = 4;        // writing the answer, one token at a time
    int n_threads_batch = 6;  // reading the prompt
    bool repack = true;       // rearrange the weights for this CPU: faster, but keeps a copy in memory
    std::function<bool(float)> progress;  // 0..1; return false to stop loading
};

struct GenOptions {
    int max_tokens = 256;
    float temperature = 0.2f;
    float top_p = 0.9f;
    uint32_t seed = 0;
    std::string grammar;  // GBNF, root rule "root"; empty for free text
};

enum class Stop { End, Length, Cancelled, Error };

struct GenResult {
    std::string text;
    Stop stop = Stop::Error;
    std::string error;
    int prompt_tokens = 0;
    int reused_tokens = 0;
    int new_tokens = 0;
    double prompt_ms = 0;
    double gen_ms = 0;
};

using ChatMessages = std::vector<std::pair<std::string, std::string>>;

class Engine {
public:
    /// Null on failure, with the reason in [error].
    static std::unique_ptr<Engine> load(LoadOptions options, std::string & error);
    ~Engine();
    Engine(const Engine &) = delete;
    Engine & operator=(const Engine &) = delete;

    std::string description() const;
    int context_size() const;
    int trained_context() const;
    uint64_t size_bytes() const;

    /// The prompt for [messages] in the model's own chat format, with the content marked, ending
    /// where the assistant speaks. False when the model's format is not known.
    bool format_chat(const ChatMessages & messages, bool assistant_start, std::string & out) const;
    int count_tokens(const std::string & text) const;

    /// Reads what [a] and [b] have in common into memory, without answering: given two prompts
    /// that differ only in the user's words, that is the instructions.
    bool prime(const std::string & a, const std::string & b, std::string & error);

    GenResult generate(const std::string & prompt, const GenOptions & options);

    /// Stops generate() or prime() from any thread, also if they begin only now. arm() makes them
    /// possible again: call it before each, at a point from which on a cancel() is meant for it.
    void cancel();
    void arm();

    /// Writes what is in memory to an open file; meant for right after prime().
    bool save_state(int fd) const;
    /// Restores a saved state. False, with nothing in memory, if it doesn't fit this model.
    bool load_state(int fd);

private:
    enum class Format { None, ChatMl, Gemma4, Builtin };
    /// Memory at an earlier point, for models that cannot forget only their latest tokens.
    struct Checkpoint {
        size_t tokens;
        std::vector<uint8_t> state;
    };

    Engine() = default;
    std::vector<int32_t> tokenize(const std::string & text) const;
    size_t rewind(size_t keep);
    int read(const std::vector<int32_t> & tokens, std::string & error);
    void add_checkpoint();
    std::string piece(int32_t token) const;

    llama_model * model_ = nullptr;
    llama_context * ctx_ = nullptr;
    const llama_vocab * vocab_ = nullptr;
    ggml_threadpool * pool_ = nullptr;
    ggml_threadpool * pool_batch_ = nullptr;
    Format format_ = Format::None;
    std::string template_;
    std::string no_thinking_;       // what the model expects before an answer without visible reasoning
    bool partial_ = false;          // recurrent, hybrid or sliding-window memory: needs checkpoints
    std::vector<int32_t> cached_;   // the tokens in memory
    size_t prefix_ = 0;             // how many of them are the shared instructions, once known
    std::vector<Checkpoint> checkpoints_;
    std::atomic<bool> cancel_{false};
    int n_batch_ = 512;
};

/// Routes llama.cpp's warnings and errors to [sink] (e.g. logcat). Call once.
void set_log_sink(void (*sink)(int level, const char * text));

/// Loads the ggml CPU library that suits this processor best. Happens once; load() calls it.
bool load_cpu_backend();

/// CPU features llama.cpp uses on this device, for diagnostics.
std::string system_info();

}  // namespace luma
