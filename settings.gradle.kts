pluginManagement {
    repositories {
        google {
            content {
                includeGroupByRegex("com\\.android.*")
                includeGroupByRegex("com\\.google.*")
                includeGroupByRegex("androidx.*")
            }
        }
        gradlePluginPortal()
        maven("https://maven-central.storage-download.googleapis.com/maven2/")
        mavenCentral()
    }
}

dependencyResolutionManagement {
    repositoriesMode.set(RepositoriesMode.FAIL_ON_PROJECT_REPOS)
    repositories {
        google()
        // Google's official mirror of Maven Central: large artifacts on Maven Central redirect to a
        // CDN host this build environment cannot reach, the mirror serves them directly.
        maven("https://maven-central.storage-download.googleapis.com/maven2/")
        mavenCentral()
    }
}

rootProject.name = "AuraLauncher"

// Platform-independent (pure Kotlin/JVM) modules
include(":core:model")
include(":core:graphics")
include(":core:assistant")
include(":core:files")
include(":core:comms")
include(":core:monitor")
include(":core:artwork")
include(":core:assistant-claude")
include(":luma:rig")
include(":tools:luma-export")

// Android modules
include(":core:design")
include(":core:data")
include(":core:system")
include(":core:widgets")
include(":feature:home")
include(":feature:library")
include(":feature:files")
include(":feature:comms")
include(":feature:settings")
include(":luma:ui")
include(":luma:llm")
include(":feature:tasks")
include(":feature:edge")
include(":feature:studio")
include(":app")
