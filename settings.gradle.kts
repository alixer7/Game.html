pluginManagement {
    repositories {
        gradlePluginPortal()
        mavenCentral()
    }
}

dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        mavenCentral()
    }
}

rootProject.name = "AuraLauncher"

// Platform-independent (pure Kotlin/JVM) modules
include(":core:model")
include(":core:graphics")
include(":core:assistant")
include(":core:files")
include(":core:monitor")
include(":core:artwork")
include(":core:assistant-claude")
include(":luma:rig")
include(":tools:luma-export")
