plugins {
    alias(libs.plugins.android.library)
    alias(libs.plugins.kotlin.serialization)
}

android {
    buildFeatures { aidl = true }
    defaultConfig { consumerProguardFiles("consumer-rules.pro") }
    // The pretend contacts and calendar databases are shared with the app's tests.
    testFixtures { enable = true }
}

dependencies {
    api(project(":core:model"))
    api(project(":core:monitor"))
    api(project(":core:files"))
    api(project(":core:assistant"))
    api(project(":core:comms"))
    api(libs.kotlinx.coroutines.android)
    implementation(libs.kotlinx.serialization.json)
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.lifecycle.process)
    implementation(libs.shizuku.api)
    implementation(libs.shizuku.provider)
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
    testImplementation(libs.robolectric)
    testImplementation(libs.androidx.test.core)
    testImplementation(libs.kotlinx.coroutines.test)
}
