// Development tool: runs the engine with a real model file from the command line.
//   llm_cli MODEL.gguf [--ctx N] [--threads N] [--grammar FILE] [--state FILE] [--system FILE] USER...
// Each USER argument is one user turn; answers are printed with timings. With --state, the system
// prompt is read once and saved there (or restored from there), as the app does.
#include <fcntl.h>
#include <unistd.h>

#include <cstdio>
#include <cstdlib>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

#include "../main/cpp/llm_engine.h"

static std::string slurp(const char * path) {
    std::ifstream f(path, std::ios::binary);
    std::stringstream ss;
    ss << f.rdbuf();
    return ss.str();
}

int main(int argc, char ** argv) {
    if (argc < 3) {
        std::fprintf(stderr, "usage: %s MODEL.gguf [--ctx N] [--threads N] [--grammar FILE] [--state FILE] [--system FILE] USER...\n", argv[0]);
        return 2;
    }
    luma::LoadOptions lo;
    lo.fd = ::open(argv[1], O_RDONLY);
    std::string grammar, state, system;
    std::vector<std::string> users;
    for (int i = 2; i < argc; ++i) {
        std::string a = argv[i];
        auto next = [&] { return i + 1 < argc ? argv[++i] : ""; };
        if (a == "--ctx") lo.n_ctx = std::atoi(next());
        else if (a == "--threads") lo.n_threads = lo.n_threads_batch = std::atoi(next());
        else if (a == "--grammar") grammar = slurp(next());
        else if (a == "--state") state = next();
        else if (a == "--system") system = slurp(next());
        else users.push_back(a);
    }
    luma::set_log_sink([](int, const char * t) { std::fputs(t, stderr); });
    std::string error;
    auto engine = luma::Engine::load(std::move(lo), error);
    if (!engine) { std::fprintf(stderr, "load failed: %s\n", error.c_str()); return 1; }
    std::printf("model: %s, context %d (trained %d), %.1f MB\n%s\n", engine->description().c_str(), engine->context_size(), engine->trained_context(),
                static_cast<double>(engine->size_bytes()) / 1e6, luma::system_info().c_str());

    // The model's own format, or ChatML when it has none that is known.
    auto format = [&](const luma::ChatMessages & chat) {
        std::string prompt;
        if (engine->format_chat(chat, true, prompt)) return prompt;
        for (const auto & m : chat) prompt += "<|im_start|>" + m.first + "\n" + luma::CONTENT_START + m.second + luma::CONTENT_END + "<|im_end|>\n";
        return prompt + "<|im_start|>assistant\n";
    };
    luma::ChatMessages chat;
    if (!system.empty()) chat.emplace_back("system", system);
    if (!state.empty() && !system.empty()) {
        const int in = ::open(state.c_str(), O_RDONLY);
        if (in >= 0 && engine->load_state(in)) {
            std::printf("state restored\n");
        } else {
            luma::ChatMessages a = chat, b = chat;
            a.emplace_back("user", "A");
            b.emplace_back("user", "?");
            if (engine->prime(format(a), format(b), error)) {
                const int out = ::open(state.c_str(), O_WRONLY | O_CREAT | O_TRUNC, 0600);
                std::printf("instructions read, %s\n", out >= 0 && engine->save_state(out) ? "saved" : "saving failed");
                if (out >= 0) ::close(out);
            } else {
                std::printf("reading the instructions failed: %s\n", error.c_str());
            }
        }
        if (in >= 0) ::close(in);
    }
    for (const auto & u : users) {
        chat.emplace_back("user", u);
        luma::GenOptions go;
        go.grammar = grammar;
        const luma::GenResult r = engine->generate(format(chat), go);
        const char * stops[] = {"end", "length", "cancelled", "error"};
        std::printf("\n> %s\n%s\n[%s%s%s | prompt %d (%d reused) in %.0f ms, %.1f tok/s | %d new in %.0f ms, %.1f tok/s]\n", u.c_str(), r.text.c_str(),
                    stops[static_cast<int>(r.stop)], r.error.empty() ? "" : ": ", r.error.c_str(),
                    r.prompt_tokens, r.reused_tokens, r.prompt_ms, (r.prompt_tokens - r.reused_tokens) * 1000.0 / (r.prompt_ms + 1e-9),
                    r.new_tokens, r.gen_ms, r.new_tokens * 1000.0 / (r.gen_ms + 1e-9));
        chat.emplace_back("assistant", r.text);
    }
    return 0;
}
