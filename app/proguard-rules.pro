# Aura release shrinking rules. Manifest components (activities, services, receivers, the
# accessibility service, notification listener and tile) are kept by AAPT automatically.

# Shizuku starts the privileged shell service by class name in its own process.
-keep class com.aura.core.system.privileged.AuraShellService { <init>(...); *; }
-keep class com.aura.core.system.privileged.IAuraShell { *; }
-keep class com.aura.core.system.privileged.IAuraShell$* { *; }

# Configuration and theme files are kotlinx.serialization models; the library ships its own
# rules for generated serializers, these keep enum names stable for the JSON format.
-keepclassmembers enum com.aura.core.model.** { <fields>; public static **[] values(); public static ** valueOf(java.lang.String); }

# Keep source file names and line numbers for readable crash reports.
-keepattributes SourceFile,LineNumberTable
-renamesourcefileattribute SourceFile

# The Anthropic SDK depends on opentelemetry-api, whose internal value classes carry the
# compile-time @AutoValue annotation. The annotation is not shipped and is never read at runtime.
-dontwarn com.google.auto.value.AutoValue
