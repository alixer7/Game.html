plugins {
    alias(libs.plugins.kotlin.jvm)
}

dependencies {
    api(project(":core:graphics"))
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
}
