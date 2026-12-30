// JNI bridge for com.aura.luma.llm.NativeEngine. Text crosses as UTF-8 byte arrays: JNI's own
// strings use a modified UTF-8 that breaks on emoji.
#include <jni.h>

#include <atomic>
#include <memory>
#include <string>

#ifdef __ANDROID__
#include <android/log.h>
#endif

#include "llm_engine.h"

namespace {

// There is one engine per process, so loading reports and stops through these.
std::atomic<int> g_progress{0};  // thousandths
std::atomic<bool> g_stop_loading{false};

luma::Engine * engine(jlong handle) { return reinterpret_cast<luma::Engine *>(handle); }

std::string to_string(JNIEnv * env, jbyteArray bytes) {
    if (!bytes) return {};
    const jsize n = env->GetArrayLength(bytes);
    std::string s(static_cast<size_t>(n), '\0');
    env->GetByteArrayRegion(bytes, 0, n, reinterpret_cast<jbyte *>(s.data()));
    return s;
}

jbyteArray to_bytes(JNIEnv * env, const std::string & s) {
    jbyteArray out = env->NewByteArray(static_cast<jsize>(s.size()));
    if (out) env->SetByteArrayRegion(out, 0, static_cast<jsize>(s.size()), reinterpret_cast<const jbyte *>(s.data()));
    return out;
}

luma::ChatMessages to_messages(JNIEnv * env, jobjectArray roles, jobjectArray contents) {
    luma::ChatMessages out;
    const jsize n = env->GetArrayLength(roles);
    out.reserve(static_cast<size_t>(n));
    for (jsize i = 0; i < n; ++i) {
        auto role = static_cast<jbyteArray>(env->GetObjectArrayElement(roles, i));
        auto content = static_cast<jbyteArray>(env->GetObjectArrayElement(contents, i));
        out.emplace_back(to_string(env, role), to_string(env, content));
        env->DeleteLocalRef(role);
        env->DeleteLocalRef(content);
    }
    return out;
}

void throw_state(JNIEnv * env, const std::string & message) {
    env->ThrowNew(env->FindClass("java/lang/IllegalStateException"), message.c_str());
}

}  // namespace

#define JNI(name) Java_com_aura_luma_llm_NativeEngine_##name

extern "C" {

JNIEXPORT jint JNICALL JNI_OnLoad(JavaVM *, void *) {
#ifdef __ANDROID__
    luma::set_log_sink([](int, const char * text) { __android_log_write(ANDROID_LOG_WARN, "LumaBrain", text); });
#endif
    return JNI_VERSION_1_6;
}

JNIEXPORT jlong JNICALL JNI(load)(JNIEnv * env, jobject, jint fd, jint contextTokens, jint threads, jint promptThreads, jboolean repack) {
    g_progress = 0;
    g_stop_loading = false;
    luma::LoadOptions o;
    o.fd = fd;
    o.n_ctx = contextTokens;
    o.n_threads = threads;
    o.n_threads_batch = promptThreads;
    o.repack = repack;
    o.progress = [](float p) {
        g_progress = static_cast<int>(p * 1000.f);
        return !g_stop_loading.load();
    };
    std::string error;
    std::unique_ptr<luma::Engine> e = luma::Engine::load(std::move(o), error);
    if (!e) {
        throw_state(env, g_stop_loading ? "stopped" : error);
        return 0;
    }
    g_progress = 1000;
    return reinterpret_cast<jlong>(e.release());
}

JNIEXPORT jint JNICALL JNI(loadProgress)(JNIEnv *, jobject) { return g_progress; }

JNIEXPORT void JNICALL JNI(stopLoading)(JNIEnv *, jobject) { g_stop_loading = true; }

JNIEXPORT void JNICALL JNI(free)(JNIEnv *, jobject, jlong handle) { delete engine(handle); }

JNIEXPORT jbyteArray JNICALL JNI(description)(JNIEnv * env, jobject, jlong handle) { return to_bytes(env, engine(handle)->description()); }

/// context size, trained context, bytes of weights
JNIEXPORT void JNICALL JNI(facts)(JNIEnv * env, jobject, jlong handle, jlongArray out) {
    const jlong facts[3] = {engine(handle)->context_size(), engine(handle)->trained_context(), static_cast<jlong>(engine(handle)->size_bytes())};
    env->SetLongArrayRegion(out, 0, 3, facts);
}

JNIEXPORT jbyteArray JNICALL JNI(systemInfo)(JNIEnv * env, jobject) { return to_bytes(env, luma::system_info()); }

JNIEXPORT jbyteArray JNICALL JNI(formatChat)(JNIEnv * env, jobject, jlong handle, jobjectArray roles, jobjectArray contents, jboolean assistantStart) {
    std::string out;
    if (!engine(handle)->format_chat(to_messages(env, roles, contents), assistantStart, out)) return nullptr;
    return to_bytes(env, out);
}

JNIEXPORT jint JNICALL JNI(countTokens)(JNIEnv * env, jobject, jlong handle, jbyteArray text) {
    return engine(handle)->count_tokens(to_string(env, text));
}

JNIEXPORT jboolean JNICALL JNI(prime)(JNIEnv * env, jobject, jlong handle, jbyteArray a, jbyteArray b) {
    std::string error;
    return engine(handle)->prime(to_string(env, a), to_string(env, b), error);
}

/// Returns the answer, or the reason when stats[0] says it failed. stats: how it ended, prompt
/// tokens, reused tokens, new tokens, prompt ms, answer ms.
JNIEXPORT jbyteArray JNICALL JNI(generate)(JNIEnv * env, jobject, jlong handle, jbyteArray prompt, jint maxTokens, jfloat temperature, jfloat topP,
                                          jint seed, jbyteArray grammar, jlongArray stats) {
    luma::GenOptions o;
    o.max_tokens = maxTokens;
    o.temperature = temperature;
    o.top_p = topP;
    o.seed = static_cast<uint32_t>(seed);
    o.grammar = to_string(env, grammar);
    const luma::GenResult r = engine(handle)->generate(to_string(env, prompt), o);
    const jlong s[6] = {static_cast<jlong>(r.stop), r.prompt_tokens, r.reused_tokens, r.new_tokens, static_cast<jlong>(r.prompt_ms), static_cast<jlong>(r.gen_ms)};
    env->SetLongArrayRegion(stats, 0, 6, s);
    return to_bytes(env, r.stop == luma::Stop::Error ? r.error : r.text);
}

JNIEXPORT void JNICALL JNI(arm)(JNIEnv *, jobject, jlong handle) { engine(handle)->arm(); }

JNIEXPORT void JNICALL JNI(cancel)(JNIEnv *, jobject, jlong handle) { engine(handle)->cancel(); }

JNIEXPORT jboolean JNICALL JNI(saveState)(JNIEnv *, jobject, jlong handle, jint fd) { return engine(handle)->save_state(fd); }

JNIEXPORT jboolean JNICALL JNI(loadState)(JNIEnv *, jobject, jlong handle, jint fd) { return engine(handle)->load_state(fd); }

}  // extern "C"
