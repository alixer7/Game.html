#include "llm_engine.h"

#include <sys/stat.h>
#include <unistd.h>

#include <algorithm>
#include <chrono>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <mutex>

#ifdef __ANDROID__
#include <dlfcn.h>
#endif

#include "ggml-backend.h"
#include "llama.h"

namespace luma {

namespace {

void (*g_sink)(int, const char *) = nullptr;

void log_callback(ggml_log_level level, const char * text, void *) {
    if (g_sink && (level == GGML_LOG_LEVEL_WARN || level == GGML_LOG_LEVEL_ERROR)) g_sink(static_cast<int>(level), text);
}

double ms_since(std::chrono::steady_clock::time_point t0) {
    return std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - t0).count();
}

bool abort_requested(void * data) { return static_cast<std::atomic<bool> *>(data)->load(std::memory_order_relaxed); }

bool contains(const std::string & s, const char * part) { return s.find(part) != std::string::npos; }

struct SamplerDeleter { void operator()(llama_sampler * s) const { llama_sampler_free(s); } };
using SamplerPtr = std::unique_ptr<llama_sampler, SamplerDeleter>;
struct BatchDeleter { void operator()(llama_batch_ext * b) const { llama_batch_ext_free(b); } };
using BatchPtr = std::unique_ptr<llama_batch_ext, BatchDeleter>;

// At most this many checkpoints: the instructions, and the ends of the latest prompts.
constexpr size_t MAX_CHECKPOINTS = 4;

/// Reasoning models take an empty reasoning block as "answer directly". Their templates spell it
/// out, e.g. '<think>\n\n</think>\n\n'; returns it with the escapes resolved, or nothing.
std::string empty_thinking_block(const std::string & tmpl) {
    size_t from = 0;
    while ((from = tmpl.find("<think>", from)) != std::string::npos) {
        std::string out = "<think>";
        size_t i = from + out.size();
        auto newlines = [&] {
            for (;;) {
                if (tmpl.compare(i, 2, "\\n") == 0) { out += '\n'; i += 2; }
                else if (i < tmpl.size() && tmpl[i] == '\n') { out += '\n'; ++i; }
                else break;
            }
        };
        newlines();
        if (tmpl.compare(i, 8, "</think>") == 0) {
            out += "</think>";
            i += 8;
            newlines();
            return out;
        }
        from += 7;
    }
    return {};
}

bool write_all(int fd, const void * data, size_t size) {
    const char * p = static_cast<const char *>(data);
    while (size > 0) {
        const ssize_t n = ::write(fd, p, size);
        if (n <= 0) return false;
        p += n;
        size -= static_cast<size_t>(n);
    }
    return true;
}

bool read_all(int fd, void * data, size_t size) {
    char * p = static_cast<char *>(data);
    while (size > 0) {
        const ssize_t n = ::read(fd, p, size);
        if (n <= 0) return false;
        p += n;
        size -= static_cast<size_t>(n);
    }
    return true;
}

struct StateHeader {
    char magic[8];
    uint64_t model_size;
    uint32_t n_ctx;
    uint32_t n_tokens;
    uint64_t state_size;
};
constexpr char STATE_MAGIC[8] = {'L', 'U', 'M', 'A', 'K', 'V', '0', '1'};
constexpr uint32_t STATE_END = 0x4c554d41;  // written last, so a file cut short is recognised

ggml_backend_reg_t cpu_registry() {
    ggml_backend_dev_t cpu = ggml_backend_dev_by_type(GGML_BACKEND_DEVICE_TYPE_CPU);
    return cpu ? ggml_backend_dev_backend_reg(cpu) : nullptr;
}

ggml_threadpool * new_threadpool(int threads, bool paused) {
    using New = ggml_threadpool * (*)(ggml_threadpool_params *);
    ggml_backend_reg_t reg = cpu_registry();
    auto create = reg ? reinterpret_cast<New>(ggml_backend_reg_get_proc_address(reg, "ggml_threadpool_new")) : nullptr;
    if (!create) return nullptr;
    ggml_threadpool_params p = ggml_threadpool_params_default(threads);
    p.paused = paused;
    return create(&p);
}

void free_threadpool(ggml_threadpool * pool) {
    using Free = void (*)(ggml_threadpool *);
    ggml_backend_reg_t reg = cpu_registry();
    auto destroy = reg ? reinterpret_cast<Free>(ggml_backend_reg_get_proc_address(reg, "ggml_threadpool_free")) : nullptr;
    if (pool && destroy) destroy(pool);
}

}  // namespace

void set_log_sink(void (*sink)(int, const char *)) {
    g_sink = sink;
    llama_log_set(log_callback, nullptr);
}

bool load_cpu_backend() {
    static std::once_flag once;
    std::call_once(once, [] {
#ifdef __ANDROID__
        // The libraries stay inside the APK, so ggml cannot find them by listing a folder. Each one
        // reports how well it suits this processor (0 = cannot run here); take the best.
        static const char * const variants[] = {
            "libggml-cpu-android_armv8.0_1.so", "libggml-cpu-android_armv8.2_1.so", "libggml-cpu-android_armv8.2_2.so",
            "libggml-cpu-android_armv8.6_1.so", "libggml-cpu-android_armv9.0_1.so", "libggml-cpu-android_armv9.2_1.so",
            "libggml-cpu-android_armv9.2_2.so",
        };
        const char * best = nullptr;
        int best_score = 0;
        for (const char * name : variants) {
            void * lib = dlopen(name, RTLD_NOW | RTLD_LOCAL);
            if (!lib) continue;
            auto score = reinterpret_cast<int (*)()>(dlsym(lib, "ggml_backend_score"));
            const int s = score ? score() : 0;
            if (s > best_score) { best_score = s; best = name; }
            dlclose(lib);
        }
        if (best) ggml_backend_load(best);
#endif
        llama_backend_init();
    });
    return cpu_registry() != nullptr;
}

std::string system_info() {
    const char * s = llama_print_system_info();
    return s ? s : "";
}

std::unique_ptr<Engine> Engine::load(LoadOptions o, std::string & error) {
    std::unique_ptr<FILE, int (*)(FILE *)> file(o.fd >= 0 ? ::fdopen(o.fd, "rb") : nullptr, &std::fclose);
    if (!file) {
        if (o.fd >= 0) ::close(o.fd);
        error = "the model file could not be opened";
        return nullptr;
    }
    if (!load_cpu_backend()) { error = "this phone's processor is not supported"; return nullptr; }
    std::unique_ptr<Engine> e(new Engine());

    llama_model_params mp = llama_model_default_params();
    mp.n_gpu_layers = 0;
    mp.load_mode = LLAMA_LOAD_MODE_MMAP;
    mp.use_extra_bufts = o.repack;
    if (o.progress) {
        mp.progress_callback = [](float p, void * f) { return (*static_cast<std::function<bool(float)> *>(f))(p); };
        mp.progress_callback_user_data = &o.progress;
    }
    e->model_ = llama_model_load_from_file_ptr(file.get(), mp);
    if (!e->model_) { error = "the file is damaged, or this kind of model is not supported"; return nullptr; }
    if (!llama_model_has_decoder(e->model_)) { error = "this model does not write text"; return nullptr; }
    e->vocab_ = llama_model_get_vocab(e->model_);

    llama_context_params cp = llama_context_default_params();
    const int trained = llama_model_n_ctx_train(e->model_);
    cp.n_ctx = static_cast<uint32_t>(trained > 0 ? std::min(o.n_ctx, trained) : o.n_ctx);
    cp.n_batch = static_cast<uint32_t>(e->n_batch_);
    cp.n_ubatch = static_cast<uint32_t>(e->n_batch_);
    cp.n_seq_max = 1;
    cp.n_threads = o.n_threads;
    cp.n_threads_batch = o.n_threads_batch;
    cp.no_perf = true;
    cp.abort_callback = abort_requested;
    cp.abort_callback_data = &e->cancel_;
    // A quantised memory halves what a long conversation takes; it needs flash attention.
    cp.flash_attn_type = LLAMA_FLASH_ATTN_TYPE_ENABLED;
    cp.type_k = GGML_TYPE_Q8_0;
    cp.type_v = GGML_TYPE_Q8_0;
    e->ctx_ = llama_init_from_model(e->model_, cp);
    if (!e->ctx_) {
        cp.flash_attn_type = LLAMA_FLASH_ATTN_TYPE_AUTO;
        cp.type_k = GGML_TYPE_F16;
        cp.type_v = GGML_TYPE_F16;
        e->ctx_ = llama_init_from_model(e->model_, cp);
    }
    if (!e->ctx_) { error = "there is not enough memory for this model"; return nullptr; }
    e->partial_ = llama_model_is_recurrent(e->model_) || llama_model_is_hybrid(e->model_) || llama_model_n_swa(e->model_) > 0;

    // Threads that live as long as the model: starting new ones for every word costs time, and a
    // phone puts new threads on its slow cores first.
    const bool two = o.n_threads != o.n_threads_batch;
    if (two) e->pool_batch_ = new_threadpool(o.n_threads_batch, false);
    e->pool_ = new_threadpool(o.n_threads, two);
    if (e->pool_) llama_attach_threadpool(e->ctx_, e->pool_, e->pool_batch_);

    if (const char * t = llama_model_chat_template(e->model_, nullptr)) e->template_ = t;
    if (contains(e->template_, "<|im_start|>") && !contains(e->template_, "<|im_sep|>") && !contains(e->template_, "<end_of_utterance>")) {
        e->format_ = Format::ChatMl;
        e->no_thinking_ = empty_thinking_block(e->template_);
    } else if (contains(e->template_, "<|turn>")) {
        e->format_ = Format::Gemma4;
    } else if (!e->template_.empty()) {
        const llama_chat_message probe{"user", "x"};
        if (llama_chat_apply_template(e->template_.c_str(), &probe, 1, true, nullptr, 0) > 0) e->format_ = Format::Builtin;
    }
    return e;
}

Engine::~Engine() {
    if (ctx_) {
        llama_detach_threadpool(ctx_);
        llama_free(ctx_);
    }
    free_threadpool(pool_);
    free_threadpool(pool_batch_);
    if (model_) llama_model_free(model_);
}

std::string Engine::description() const {
    char buf[256];
    const int n = llama_model_desc(model_, buf, sizeof(buf));
    return n > 0 ? std::string(buf, std::min<size_t>(static_cast<size_t>(n), sizeof(buf) - 1)) : std::string();
}

int Engine::context_size() const { return static_cast<int>(llama_n_ctx(ctx_)); }
int Engine::trained_context() const { return llama_model_n_ctx_train(model_); }
uint64_t Engine::size_bytes() const { return llama_model_size(model_); }

bool Engine::format_chat(const ChatMessages & messages, bool assistant_start, std::string & out) const {
    // Content keeps no marks of its own, so it cannot end its own marked range.
    auto marked = [](const std::string & text) {
        std::string s(1, CONTENT_START);
        s += text;
        std::replace_if(s.begin() + 1, s.end(), [](char c) { return c == CONTENT_START || c == CONTENT_END; }, ' ');
        s += CONTENT_END;
        return s;
    };
    out.clear();
    switch (format_) {
        case Format::ChatMl:
            for (const auto & m : messages) {
                out += "<|im_start|>" + m.first + "\n";
                if (m.first == "assistant") out += no_thinking_;
                out += marked(m.second) + "<|im_end|>\n";
            }
            if (assistant_start) out += "<|im_start|>assistant\n" + no_thinking_;
            return true;
        case Format::Gemma4:
            for (const auto & m : messages) {
                out += "<|turn>" + (m.first == "assistant" ? std::string("model") : m.first) + "\n" + marked(m.second) + "<turn|>\n";
            }
            if (assistant_start) out += "<|turn>model\n";
            return true;
        case Format::Builtin: {
            std::vector<std::string> contents;
            contents.reserve(messages.size());
            for (const auto & m : messages) contents.push_back(marked(m.second));
            std::vector<llama_chat_message> msgs;
            for (size_t i = 0; i < messages.size(); ++i) msgs.push_back({messages[i].first.c_str(), contents[i].c_str()});
            const int32_t n = llama_chat_apply_template(template_.c_str(), msgs.data(), msgs.size(), assistant_start, nullptr, 0);
            if (n < 0) return false;
            out.resize(static_cast<size_t>(n) + 1);
            llama_chat_apply_template(template_.c_str(), msgs.data(), msgs.size(), assistant_start, out.data(), static_cast<int32_t>(out.size()));
            out.resize(static_cast<size_t>(n));
            return true;
        }
        case Format::None: break;
    }
    return false;
}

std::vector<int32_t> Engine::tokenize(const std::string & text) const {
    std::vector<int32_t> out;
    auto append = [&](size_t from, size_t to, bool markup) {
        if (from >= to) return;
        const size_t before = out.size();
        const auto len = static_cast<int32_t>(to - from);
        out.resize(before + (to - from) + 8);
        int32_t n = llama_tokenize(vocab_, text.data() + from, len, out.data() + before, static_cast<int32_t>(out.size() - before), false, markup);
        if (n < 0) {
            out.resize(before + static_cast<size_t>(-n));
            n = llama_tokenize(vocab_, text.data() + from, len, out.data() + before, -n, false, markup);
        }
        out.resize(before + static_cast<size_t>(std::max(n, 0)));
    };
    size_t i = 0;
    while (i < text.size()) {
        const size_t open = std::min(text.find(CONTENT_START, i), text.size());
        append(i, open, true);
        if (open == text.size()) break;
        const size_t close = std::min(text.find(CONTENT_END, open), text.size());
        append(open + 1, close, false);
        i = close + 1;
    }
    // Some templates write the start token themselves; add it only where it is missing.
    const llama_token bos = llama_vocab_bos(vocab_);
    if (llama_vocab_get_add_bos(vocab_) && bos != LLAMA_TOKEN_NULL && (out.empty() || out[0] != bos)) out.insert(out.begin(), bos);
    return out;
}

int Engine::count_tokens(const std::string & text) const { return static_cast<int>(tokenize(text).size()); }

std::string Engine::piece(int32_t token) const {
    char buf[128];
    int32_t n = llama_token_to_piece(vocab_, token, buf, sizeof(buf), 0, false);
    if (n >= 0) return std::string(buf, static_cast<size_t>(n));
    std::string big(static_cast<size_t>(-n), '\0');
    n = llama_token_to_piece(vocab_, token, big.data(), static_cast<int32_t>(big.size()), 0, false);
    big.resize(n > 0 ? static_cast<size_t>(n) : 0);
    return big;
}

void Engine::add_checkpoint() {
    if (!partial_ || cached_.empty()) return;
    while (!checkpoints_.empty() && checkpoints_.back().tokens >= cached_.size()) checkpoints_.pop_back();
    // The first one, at the end of the instructions, is the one every new request returns to.
    if (checkpoints_.size() >= MAX_CHECKPOINTS) checkpoints_.erase(checkpoints_.begin() + 1);
    Checkpoint c{cached_.size(), std::vector<uint8_t>(llama_state_seq_get_size_ext(ctx_, 0, LLAMA_STATE_SEQ_FLAGS_PARTIAL_ONLY))};
    if (llama_state_seq_get_data_ext(ctx_, c.state.data(), c.state.size(), 0, LLAMA_STATE_SEQ_FLAGS_PARTIAL_ONLY) == c.state.size()) {
        checkpoints_.push_back(std::move(c));
    }
}

/// Forgets everything after the first [keep] tokens. Memory that can only be restored at a
/// checkpoint may have to forget more; returns how many tokens stayed.
size_t Engine::rewind(size_t keep) {
    llama_memory_t mem = llama_get_memory(ctx_);
    while (!checkpoints_.empty() && checkpoints_.back().tokens > keep) checkpoints_.pop_back();
    if (keep > 0 && !partial_ && llama_memory_seq_rm(mem, 0, static_cast<llama_pos>(keep), -1)) {
        cached_.resize(std::min(keep, cached_.size()));
        return cached_.size();
    }
    if (keep > 0 && !checkpoints_.empty()) {
        const Checkpoint & c = checkpoints_.back();
        if (llama_state_seq_set_data_ext(ctx_, c.state.data(), c.state.size(), 0, LLAMA_STATE_SEQ_FLAGS_PARTIAL_ONLY) == c.state.size() &&
            llama_memory_seq_rm(mem, 0, static_cast<llama_pos>(c.tokens), -1)) {
            cached_.resize(c.tokens);
            return cached_.size();
        }
    }
    llama_memory_clear(mem, true);
    cached_.clear();
    checkpoints_.clear();
    return 0;
}

/// Reads the rest of [tokens] into memory, which must hold their beginning. 0 on success, 2 when
/// cancelled, another code on failure.
int Engine::read(const std::vector<int32_t> & tokens, std::string & error) {
    BatchPtr batch(llama_batch_ext_init(ctx_));
    if (!batch) { error = "out of memory"; return -2; }
    while (cached_.size() < tokens.size()) {
        const size_t i = cached_.size();
        size_t end = std::min(tokens.size(), i + static_cast<size_t>(n_batch_));
        // Stop once where the instructions end, so there can be a checkpoint exactly there.
        if (partial_ && i < prefix_ && prefix_ < end) end = prefix_;
        llama_batch_ext_clear(batch.get());
        for (size_t j = i; j < end; ++j) {
            const int32_t idx = llama_batch_ext_add_token(batch.get(), 0, tokens[j]);
            const llama_pos pos = static_cast<llama_pos>(j);
            if (idx < 0 || !llama_batch_ext_set_pos(batch.get(), idx, &pos)) { error = "the model rejected the input"; return -1; }
            if (j + 1 == tokens.size()) llama_batch_ext_set_output_logits(batch.get(), idx, true);
        }
        const int32_t rc = llama_process(ctx_, LLAMA_PROCESS_TYPE_DECODE, batch.get());
        if (rc != 0) {
            rewind(i);  // part of this batch may be in memory
            if (rc == 2 || cancel_.load()) return 2;
            error = rc == 1 ? "the conversation no longer fits the model's memory" : "the model failed (code " + std::to_string(rc) + ")";
            return rc;
        }
        cached_.insert(cached_.end(), tokens.begin() + static_cast<ptrdiff_t>(i), tokens.begin() + static_cast<ptrdiff_t>(end));
        if (cached_.size() == prefix_) add_checkpoint();
    }
    return 0;
}

bool Engine::prime(const std::string & a, const std::string & b, std::string & error) {
    cancel_.store(false);
    std::vector<int32_t> tokens = tokenize(a);
    const std::vector<int32_t> other = tokenize(b);
    size_t shared = 0;
    while (shared < tokens.size() && shared < other.size() && tokens[shared] == other[shared]) ++shared;
    tokens.resize(shared);
    if (tokens.empty()) { error = "the prompts have nothing in common"; return false; }
    if (static_cast<int>(tokens.size()) >= context_size()) { error = "the instructions do not fit this memory size"; return false; }
    prefix_ = shared;

    size_t common = 0;
    while (common < tokens.size() && common < cached_.size() && tokens[common] == cached_[common]) ++common;
    if (common == tokens.size()) return true;
    if (common < cached_.size()) rewind(common);
    return read(tokens, error) == 0;
}

GenResult Engine::generate(const std::string & prompt, const GenOptions & o) {
    GenResult r;
    cancel_.store(false);

    const std::vector<int32_t> tokens = tokenize(prompt);
    r.prompt_tokens = static_cast<int>(tokens.size());
    const int room = context_size() - r.prompt_tokens - 1;
    if (tokens.empty() || room < 8) { r.error = "the request does not fit the model's memory"; return r; }
    const int max_new = std::min(o.max_tokens, room);

    SamplerPtr grammar;
    if (!o.grammar.empty()) {
        grammar.reset(llama_sampler_init_grammar(vocab_, o.grammar.c_str(), "root"));
        if (!grammar) { r.error = "the answer format could not be prepared"; return r; }
    }

    // Keep what the previous prompt shares with this one. The last token is always read again, so
    // that there are fresh scores for the first word.
    size_t common = 0;
    while (common + 1 < tokens.size() && common < cached_.size() && tokens[common] == cached_[common]) ++common;
    if (common < cached_.size()) rewind(common);
    r.reused_tokens = static_cast<int>(cached_.size());

    auto t0 = std::chrono::steady_clock::now();
    const int rc = read(tokens, r.error);
    r.prompt_ms = ms_since(t0);
    if (rc == 2) { r.stop = Stop::Cancelled; return r; }
    if (rc != 0) return r;
    add_checkpoint();

    SamplerPtr chain(llama_sampler_chain_init(llama_sampler_chain_default_params()));
    if (o.temperature > 0.f) {
        llama_sampler_chain_add(chain.get(), llama_sampler_init_top_k(40));
        llama_sampler_chain_add(chain.get(), llama_sampler_init_top_p(o.top_p, 1));
        llama_sampler_chain_add(chain.get(), llama_sampler_init_temp(o.temperature));
        llama_sampler_chain_add(chain.get(), llama_sampler_init_dist(o.seed != 0 ? o.seed : LLAMA_DEFAULT_SEED));
    } else {
        llama_sampler_chain_add(chain.get(), llama_sampler_init_greedy());
    }

    const int n_vocab = llama_vocab_n_tokens(vocab_);
    std::vector<llama_token_data> candidates(static_cast<size_t>(n_vocab));
    auto fill = [&](const float * logits) {
        for (int i = 0; i < n_vocab; ++i) candidates[static_cast<size_t>(i)] = {i, logits[i], 0.f};
        return llama_token_data_array{candidates.data(), candidates.size(), -1, false};
    };

    t0 = std::chrono::steady_clock::now();
    BatchPtr batch(llama_batch_ext_init(ctx_));
    if (!batch) { r.error = "out of memory"; return r; }
    r.stop = Stop::Length;
    for (int step = 0; step < max_new; ++step) {
        if (cancel_.load()) { r.stop = Stop::Cancelled; break; }
        const float * logits = llama_get_logits_ith(ctx_, -1);
        if (!logits) { r.error = "the model returned nothing"; r.stop = Stop::Error; break; }

        // Pick freely first and check the pick against the grammar; only when it does not fit,
        // filter every word by the grammar and pick again. Checking one word is far cheaper than
        // filtering the whole vocabulary at every step.
        llama_token_data_array cur = fill(logits);
        llama_sampler_apply(chain.get(), &cur);
        llama_token token = cur.selected >= 0 ? cur.data[cur.selected].id : LLAMA_TOKEN_NULL;
        if (grammar) {
            bool fits = token != LLAMA_TOKEN_NULL;
            if (fits) {
                llama_token_data one{token, 1.f, 0.f};
                llama_token_data_array single{&one, 1, -1, false};
                llama_sampler_apply(grammar.get(), &single);
                fits = !std::isinf(one.logit);
            }
            if (!fits) {
                cur = fill(logits);
                llama_sampler_apply(grammar.get(), &cur);
                llama_sampler_apply(chain.get(), &cur);
                const bool found = cur.selected >= 0 && !std::isinf(cur.data[cur.selected].logit);
                if (!found) { r.error = "no word fits the answer format"; r.stop = Stop::Error; break; }
                token = cur.data[cur.selected].id;
            }
            llama_sampler_accept(grammar.get(), token);
        }
        llama_sampler_accept(chain.get(), token);
        if (llama_vocab_is_eog(vocab_, token)) { r.stop = Stop::End; break; }
        r.text += piece(token);
        ++r.new_tokens;
        if (step + 1 == max_new) break;

        llama_batch_ext_clear(batch.get());
        const int32_t idx = llama_batch_ext_add_token(batch.get(), 0, token);
        const llama_pos pos = static_cast<llama_pos>(cached_.size());
        llama_batch_ext_set_pos(batch.get(), idx, &pos);
        llama_batch_ext_set_output_logits(batch.get(), idx, true);
        const int32_t rc2 = llama_process(ctx_, LLAMA_PROCESS_TYPE_DECODE, batch.get());
        if (rc2 != 0) {
            rewind(cached_.size());
            r.stop = (rc2 == 2 || cancel_.load()) ? Stop::Cancelled : Stop::Error;
            if (r.stop == Stop::Error) r.error = "the model failed while answering (code " + std::to_string(rc2) + ")";
            break;
        }
        cached_.push_back(token);
    }
    r.gen_ms = ms_since(t0);
    return r;
}

void Engine::cancel() { cancel_.store(true); }

bool Engine::save_state(int fd) const {
    if (cached_.empty()) return false;
    std::vector<uint8_t> state(llama_state_seq_get_size(ctx_, 0));
    if (llama_state_seq_get_data(ctx_, state.data(), state.size(), 0) != state.size()) return false;
    StateHeader h{};
    std::memcpy(h.magic, STATE_MAGIC, sizeof(h.magic));
    h.model_size = size_bytes();
    h.n_ctx = static_cast<uint32_t>(context_size());
    h.n_tokens = static_cast<uint32_t>(cached_.size());
    h.state_size = state.size();
    return write_all(fd, &h, sizeof(h)) && write_all(fd, cached_.data(), cached_.size() * sizeof(int32_t)) &&
           write_all(fd, state.data(), state.size()) && write_all(fd, &STATE_END, sizeof(STATE_END));
}

bool Engine::load_state(int fd) {
    rewind(0);
    prefix_ = 0;
    StateHeader h{};
    struct stat st{};
    if (::fstat(fd, &st) != 0 || !read_all(fd, &h, sizeof(h)) || std::memcmp(h.magic, STATE_MAGIC, sizeof(h.magic)) != 0) return false;
    if (h.model_size != size_bytes() || h.n_ctx != static_cast<uint32_t>(context_size()) || h.n_tokens == 0 || h.n_tokens >= h.n_ctx) return false;
    const uint64_t expected = sizeof(h) + h.n_tokens * sizeof(int32_t) + h.state_size + sizeof(STATE_END);
    if (static_cast<uint64_t>(st.st_size) != expected) return false;

    std::vector<int32_t> tokens(h.n_tokens);
    std::vector<uint8_t> state(h.state_size);
    uint32_t end = 0;
    if (!read_all(fd, tokens.data(), tokens.size() * sizeof(int32_t)) || !read_all(fd, state.data(), state.size()) ||
        !read_all(fd, &end, sizeof(end)) || end != STATE_END) return false;
    if (llama_state_seq_set_data(ctx_, state.data(), state.size(), 0) == 0) { rewind(0); return false; }
    cached_ = std::move(tokens);
    prefix_ = cached_.size();
    add_checkpoint();
    return true;
}

}  // namespace luma
