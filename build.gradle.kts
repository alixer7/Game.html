import com.android.build.api.dsl.ApplicationExtension
import com.android.build.api.dsl.CommonExtension
import com.android.build.api.dsl.LibraryExtension
import org.jetbrains.kotlin.gradle.dsl.JvmTarget
import org.jetbrains.kotlin.gradle.dsl.KotlinAndroidProjectExtension
import org.jetbrains.kotlin.gradle.dsl.KotlinJvmProjectExtension

plugins {
    alias(libs.plugins.kotlin.jvm) apply false
    alias(libs.plugins.kotlin.serialization) apply false
    alias(libs.plugins.kotlin.compose) apply false
    alias(libs.plugins.android.application) apply false
    alias(libs.plugins.android.library) apply false
    alias(libs.plugins.roborazzi) apply false
}

object AuraSdk {
    const val COMPILE = 37
    const val COMPILE_MINOR = 2
    const val TARGET = 36
    const val MIN = 31
}

// Shared configuration for the platform-independent (pure JVM) modules.
// Bytecode targets Java 17 so the same jars are consumable by Android modules.
subprojects {
    plugins.withId("org.jetbrains.kotlin.jvm") {
        extensions.configure<JavaPluginExtension> {
            sourceCompatibility = JavaVersion.VERSION_17
            targetCompatibility = JavaVersion.VERSION_17
        }
        extensions.configure<KotlinJvmProjectExtension> {
            compilerOptions {
                jvmTarget.set(JvmTarget.JVM_17)
                freeCompilerArgs.addAll("-Xjsr305=strict")
            }
        }
        tasks.withType<Test>().configureEach {
            testLogging { events("failed"); exceptionFormat = org.gradle.api.tasks.testing.logging.TestExceptionFormat.FULL }
            // Android always uses UTF-8 file names; make the test JVM match so Arabic names work.
            environment("LC_ALL", "C.UTF-8")
            environment("LANG", "C.UTF-8")
            jvmArgs("-Dsun.jnu.encoding=UTF-8", "-Dfile.encoding=UTF-8")
        }
    }

    // Shared configuration for Android modules (AGP 9 compiles Kotlin itself).
    fun CommonExtension.auraDefaults() {
        compileSdk {
            version = release(AuraSdk.COMPILE) { minorApiLevel = AuraSdk.COMPILE_MINOR }
        }
        defaultConfig.minSdk = AuraSdk.MIN
        compileOptions.sourceCompatibility = JavaVersion.VERSION_17
        compileOptions.targetCompatibility = JavaVersion.VERSION_17
        testOptions.unitTests.isIncludeAndroidResources = true
        testOptions.unitTests.isReturnDefaultValues = true
        lint.abortOnError = false
        lint.checkReleaseBuilds = false
    }
    plugins.withId("com.android.library") {
        extensions.configure<LibraryExtension> {
            auraDefaults()
            namespace = "com.aura." + path.removePrefix(":").replace(':', '.').replace('-', '_')
        }
    }
    plugins.withId("com.android.application") {
        extensions.configure<ApplicationExtension> { auraDefaults() }
    }
    plugins.withId("org.jetbrains.kotlin.plugin.compose") {
        extensions.findByType(LibraryExtension::class.java)?.buildFeatures?.compose = true
        extensions.findByType(ApplicationExtension::class.java)?.buildFeatures?.compose = true
    }
    plugins.withId("com.android.base") {
        extensions.findByType(KotlinAndroidProjectExtension::class.java)?.compilerOptions {
            jvmTarget.set(JvmTarget.JVM_17)
            freeCompilerArgs.addAll("-Xjsr305=strict")
        }
        tasks.withType<Test>().configureEach {
            testLogging { events("failed"); exceptionFormat = org.gradle.api.tasks.testing.logging.TestExceptionFormat.FULL }
            environment("LC_ALL", "C.UTF-8")
            environment("LANG", "C.UTF-8")
            jvmArgs("-Dsun.jnu.encoding=UTF-8", "-Dfile.encoding=UTF-8", "-Xmx3g")
            systemProperty("robolectric.logging.enabled", "false")
            // Robolectric fetches android-all jars at run time; use the same Maven Central mirror.
            systemProperty("robolectric.dependency.repo.url", "https://maven-central.storage-download.googleapis.com/maven2")
        }
    }
}
