# Third-party code in `:luma:llm`

## llama.cpp

| | |
|---|---|
| What | Runs GGUF language models; Luma's on-device brain is built on it |
| Source | https://github.com/ggml-org/llama.cpp |
| Version | v1.2.0, commit `7b923e60af99239b876f33c192b736623ab573cf` |
| Licence | MIT, see [`llama.cpp/LICENSE`](llama.cpp/LICENSE) |
| Changes | None: every file here is identical to the release |

Only what the phone build needs is kept: `include/`, `src/` and `ggml/` with the CPU backend. Left
out: every other ggml backend (CUDA, Vulkan, Metal, OpenCL, Hexagon and the rest), the KleidiAI and
SpacemiT parts of the CPU backend, `common/`, the command-line tools, the server, tests, examples
and conversion scripts.

It is built by `src/main/cpp/llama.cmake`, not by llama.cpp's own top-level `CMakeLists.txt`.

### Updating

1. Check out the new release in a separate folder and copy `LICENSE`, `include/`, `src/` and `ggml/`
   over this copy, leaving out the same parts.
2. Update the version and commit in this file and in `src/main/cpp/llama.cmake`.
3. Build the host tool and library (`src/host`), then run `BrainBench` with at least one model per
   supported architecture. The API changes between releases; `llm_engine.cpp` is the only file that
   uses it.
