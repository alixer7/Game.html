cmake_minimum_required(VERSION 3.22.1)
project(lumallm C CXX)

include(${CMAKE_CURRENT_LIST_DIR}/llama.cmake)

# The JNI library the app loads. The ggml CPU variants are separate libraries that ggml picks
# from the app's native library folder, so they must be packaged too: AGP packages every shared
# library the build produces, and add_dependencies makes them part of this target.
add_library(lumallm SHARED llm_jni.cpp)
set_target_properties(lumallm PROPERTIES CXX_STANDARD 17 CXX_STANDARD_REQUIRED ON)
target_link_libraries(lumallm PRIVATE llm_engine log)
if(TARGET ggml-cpu)
    add_dependencies(lumallm ggml-cpu)
endif()
foreach(t ggml-cpu-android_armv8.0_1 ggml-cpu-android_armv8.2_1 ggml-cpu-android_armv8.2_2 ggml-cpu-android_armv8.6_1 ggml-cpu-android_armv9.0_1 ggml-cpu-android_armv9.2_1 ggml-cpu-android_armv9.2_2)
    if(TARGET ${t})
        add_dependencies(lumallm ${t})
    endif()
endforeach()
