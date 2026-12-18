plugins {
    alias(libs.plugins.kotlin.jvm)
}

dependencies {
    api(project(":core:graphics"))
    testImplementation(project(":core:model"))
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
}
