plugins {
    alias(libs.plugins.android.library)
}

android {
    ndkVersion = "30.0.16248370"
    buildFeatures { aidl = true }
    defaultConfig {
        // Language models need a 64-bit ARM processor; on others the brain reports itself unsupported.
        ndk { abiFilters += "arm64-v8a" }
        externalNativeBuild {
            cmake {
                // Always optimised: an unoptimised model runs too slowly to be of any use.
                arguments += listOf("-DCMAKE_BUILD_TYPE=Release", "-DANDROID_STL=c++_shared")
                targets += "lumallm"
            }
        }
    }
    externalNativeBuild {
        cmake {
            path("src/main/cpp/CMakeLists.txt")
            version = "3.31.6"
        }
    }
}

dependencies {
    api(project(":core:assistant"))
    api(libs.kotlinx.coroutines.android)
    implementation(libs.androidx.core.ktx)
    testImplementation(testFixtures(project(":core:assistant")))
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
    testImplementation(libs.robolectric)
    testImplementation(libs.androidx.test.core)
    testImplementation(libs.kotlinx.coroutines.test)
    testImplementation(libs.kotlinx.serialization.json)
}

// BrainBench runs only when it is given a model and the native library built for this machine:
//   ./gradlew :luma:llm:testDebugUnitTest --tests '*BrainBench*' -Paura.llm.lib=... -Paura.llm.model=...
tasks.withType<Test>().configureEach {
    val given = listOf("aura.llm.lib", "aura.llm.model", "aura.llm.only", "aura.llm.report", "aura.llm.context", "aura.llm.commands")
        .mapNotNull { key -> (findProperty(key) as String?)?.let { key to it } }
    given.forEach { (key, value) -> systemProperty(key, value) }
    if (given.isNotEmpty()) outputs.upToDateWhen { false }
}
