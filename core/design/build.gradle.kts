plugins {
    alias(libs.plugins.android.library)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.roborazzi)
}

dependencies {
    api(project(":core:model"))
    api(project(":core:graphics"))
    api(project(":core:artwork"))
    api(platform(libs.compose.bom))
    api(libs.compose.ui)
    api(libs.compose.foundation)
    api(libs.compose.animation)
    api(libs.compose.material3)
    api(libs.androidx.core.ktx)
    api(libs.androidx.lifecycle.runtime.compose)
    // Overlay windows (edge panel, floating Luma) give their Compose views a ViewModelStoreOwner.
    implementation(libs.androidx.lifecycle.viewmodel)
    api(libs.kotlinx.coroutines.android)
    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test)
    testImplementation(libs.robolectric)
    testImplementation(libs.androidx.test.core)
    testImplementation(libs.compose.ui.test.junit4)
    testImplementation(libs.roborazzi)
    testImplementation(libs.roborazzi.compose)
    debugImplementation(libs.compose.ui.test.manifest)
}
