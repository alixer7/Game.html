# Builds the vendored llama.cpp (third_party/llama.cpp, CPU backend only) for both the Android
# library and the host test tool. On Android the CPU backend is built once per ARM feature level
# (dot product, i8mm, SVE2, SME...) and the best one is loaded at run time; on the host one build
# for the local machine is enough.
set(LLAMA_DIR ${CMAKE_CURRENT_LIST_DIR}/../../../third_party/llama.cpp)

set(BUILD_SHARED_LIBS ON CACHE BOOL "" FORCE)
set(GGML_OPENMP OFF CACHE BOOL "" FORCE)
set(GGML_LLAMAFILE OFF CACHE BOOL "" FORCE)
set(GGML_CPU_KLEIDIAI OFF CACHE BOOL "" FORCE)
set(GGML_BUILD_TESTS OFF CACHE BOOL "" FORCE)
set(GGML_BUILD_EXAMPLES OFF CACHE BOOL "" FORCE)
if(ANDROID)
    set(GGML_NATIVE OFF CACHE BOOL "" FORCE)
    set(GGML_BACKEND_DL ON CACHE BOOL "" FORCE)
    set(GGML_CPU_ALL_VARIANTS ON CACHE BOOL "" FORCE)
endif()

# The vendored release, so version strings name it and not this repository's own commit.
# Keep in step with third_party/README.md.
set(LLAMA_VERSION 1.2.0)
set(LLAMA_BUILD_COMMIT 7b923e60)
set(GGML_BUILD_COMMIT ${LLAMA_BUILD_COMMIT})
set(GIT_EXE OFF CACHE STRING "ggml would otherwise report this repository's commit" FORCE)

add_subdirectory(${LLAMA_DIR}/ggml ${CMAKE_BINARY_DIR}/ggml EXCLUDE_FROM_ALL)
configure_file(${LLAMA_DIR}/src/llama-version.h.in ${CMAKE_BINARY_DIR}/generated/llama-version.h @ONLY)

file(GLOB LLAMA_SOURCES ${LLAMA_DIR}/src/*.cpp ${LLAMA_DIR}/src/models/*.cpp)
add_library(llama STATIC ${LLAMA_SOURCES})
set_target_properties(llama PROPERTIES
    POSITION_INDEPENDENT_CODE ON
    CXX_STANDARD 17
    CXX_STANDARD_REQUIRED ON
    UNITY_BUILD ON
    UNITY_BUILD_BATCH_SIZE 12)
target_include_directories(llama PUBLIC ${LLAMA_DIR}/include PRIVATE ${LLAMA_DIR}/src ${CMAKE_BINARY_DIR}/generated)
target_link_libraries(llama PUBLIC ggml)

add_library(llm_engine STATIC ${CMAKE_CURRENT_LIST_DIR}/llm_engine.cpp)
set_target_properties(llm_engine PROPERTIES POSITION_INDEPENDENT_CODE ON CXX_STANDARD 17 CXX_STANDARD_REQUIRED ON)
target_link_libraries(llm_engine PUBLIC llama)
