plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.roborazzi)
}

android {
    namespace = "com.aura.launcher"
    defaultConfig {
        applicationId = "com.aura.launcher"
        targetSdk = 36
        versionCode = 2
        versionName = "0.2.0"
    }
    signingConfigs {
        // The development key that signed every test build so far, kept with the project so that a
        // new build installs over the previous one and keeps the user's designs and settings. It is
        // not a secret (Android's standard debug credentials): sign published builds with your own.
        create("dev") {
            storeFile = rootProject.file("keystore/aura-debug.keystore")
            storePassword = "android"
            keyAlias = "androiddebugkey"
            keyPassword = "android"
        }
    }
    buildTypes {
        debug {
            signingConfig = signingConfigs.getByName("dev")
        }
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            signingConfig = signingConfigs.getByName("dev")
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }
    testOptions { unitTests { isIncludeAndroidResources = true } }
    packaging {
        // GraalVM native-image configuration from the Anthropic SDK and OpenTelemetry: nothing on
        // Android reads it, and the SDK's reflection list alone is 4.9 MB uncompressed.
        resources { excludes += "META-INF/native-image/**" }
    }
}

dependencies {
    implementation(project(":core:design"))
    implementation(project(":core:data"))
    implementation(project(":core:system"))
    implementation(project(":core:widgets"))
    implementation(project(":feature:home"))
    implementation(project(":feature:library"))
    implementation(project(":feature:files"))
    implementation(project(":feature:comms"))
    implementation(project(":feature:settings"))
    implementation(project(":feature:tasks"))
    implementation(project(":feature:edge"))
    implementation(project(":feature:studio"))
    implementation(project(":luma:ui"))
    implementation(project(":luma:llm"))
    implementation(project(":core:assistant-claude"))
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(libs.androidx.lifecycle.process)
    implementation(libs.androidx.profileinstaller)

    testImplementation(testFixtures(project(":core:widgets")))
    testImplementation(testFixtures(project(":core:system")))
    testImplementation(testFixtures(project(":core:assistant")))
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
    testImplementation(libs.robolectric)
    testImplementation(libs.androidx.test.core)
    testImplementation(libs.kotlinx.coroutines.test)
    testImplementation(libs.compose.ui.test.junit4)
    testImplementation(libs.roborazzi)
    testImplementation(libs.roborazzi.compose)
    debugImplementation(libs.compose.ui.test.manifest)
}
