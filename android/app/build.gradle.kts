plugins {
    id("com.android.application")
}

android {
    namespace = "com.douyinremote.app"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.douyinremote.app"
        minSdk = 26
        targetSdk = 35
        versionCode = 20
        versionName = "2.0.1"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            isShrinkResources = false
            // Personal sideload build: signed with the standard local Android debug key.
            signingConfig = signingConfigs.getByName("debug")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    implementation("androidx.appcompat:appcompat:1.6.1")
    implementation("androidx.core:core:1.13.1")
    implementation("com.google.android.material:material:1.10.0")
}
