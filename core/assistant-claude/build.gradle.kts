plugins {
    alias(libs.plugins.kotlin.jvm)
}

dependencies {
    api(project(":core:assistant"))
    implementation(libs.anthropic.java)
    implementation(libs.kotlinx.serialization.json)
    implementation(libs.kotlinx.coroutines.core)
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
    testImplementation(libs.kotlinx.coroutines.test)
}
