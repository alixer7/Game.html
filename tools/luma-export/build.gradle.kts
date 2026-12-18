plugins {
    alias(libs.plugins.kotlin.jvm)
    application
}

dependencies {
    implementation(project(":luma:rig"))
    implementation(project(":core:artwork"))
    implementation(project(":core:model"))
}

application {
    mainClass.set("com.aura.tools.lumaexport.MainKt")
    applicationDefaultJvmArgs = listOf("-Djava.awt.headless=true")
}

tasks.named<JavaExec>("run") {
    workingDir = rootProject.projectDir
}
