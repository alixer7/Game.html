package com.aura.luma.llm;

import android.os.Bundle;
import android.os.ParcelFileDescriptor;

/**
 * A language model in its own isolated process. Calls into the model run one at a time;
 * stopLoading() and cancel() reach the one that is running.
 */
interface ILlmService {
    /** Loads the model in an open file. Answers with its facts, or with "error". */
    Bundle load(in ParcelFileDescriptor model, int contextTokens, int threads, int promptThreads, boolean repack);
    /** How far load() has come, in thousandths. */
    int loadProgress();
    void stopLoading();

    String formatChat(in String[] roles, in String[] contents, boolean assistantStart);
    int countTokens(String text);
    /** Reads the instructions, which stay in memory. */
    boolean prepare(String system);
    /** Writes what is in memory to an open file, or takes it from there. */
    boolean saveState(in ParcelFileDescriptor file);
    boolean loadState(in ParcelFileDescriptor file);

    /** call: a number that cancel() can name. Each is higher than the last. */
    Bundle generate(int call, String prompt, int maxTokens, float temperature, float topP, int seed, String grammar);
    /** Stops that call, also when it has not begun yet. */
    void cancel(int call);
}
