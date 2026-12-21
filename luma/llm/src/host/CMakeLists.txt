# Host build of the engine with a small command-line tool, for testing it with a real model file
# on a development machine:  cmake -S luma/llm/src/host -B build/llm-host -DCMAKE_BUILD_TYPE=Release
cmake_minimum_required(VERSION 3.22.1)
project(lumallm_host C CXX)
set(CMAKE_POSITION_INDEPENDENT_CODE ON)
include(${CMAKE_CURRENT_LIST_DIR}/../main/cpp/llama.cmake)
add_executable(llm_cli llm_cli.cpp)
set_target_properties(llm_cli PROPERTIES CXX_STANDARD 17 CXX_STANDARD_REQUIRED ON)
target_link_libraries(llm_cli PRIVATE llm_engine)

# The same JNI library the app uses, built for this machine: lets a JVM test run the whole
# assistant with a real model (see BrainBench).
find_package(JNI)
if(JNI_FOUND)
    add_library(lumallm SHARED ../main/cpp/llm_jni.cpp)
    set_target_properties(lumallm PROPERTIES CXX_STANDARD 17 CXX_STANDARD_REQUIRED ON)
    target_include_directories(lumallm PRIVATE ${JNI_INCLUDE_DIRS})
    target_link_libraries(lumallm PRIVATE llm_engine)
endif()
