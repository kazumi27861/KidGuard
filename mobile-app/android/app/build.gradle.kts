import java.io.FileInputStream
import java.util.Properties

plugins {
    id("com.android.application")
    // The Flutter Gradle Plugin must be applied after the Android and Kotlin Gradle plugins.
    id("dev.flutter.flutter-gradle-plugin")
}

val isPublicKeylessBuild = System.getenv("KIDGUARD_PUBLIC_BUILD") == "1" ||
    project.hasProperty("publicBuild")
if (!isPublicKeylessBuild && file("google-services.json").exists()) {
    apply(plugin = "com.google.gms.google-services")
} else {
    logger.lifecycle("[KidGuard] Skipping com.google.gms.google-services plugin (keyless public build or missing google-services.json).")
}

val keystoreProperties = Properties()
val keystorePropertiesFile = rootProject.file("key.properties")
if (keystorePropertiesFile.exists()) {
    FileInputStream(keystorePropertiesFile).use { keystoreProperties.load(it) }
}

android {
    namespace = "com.kidguard.parent"
    compileSdk = 37
    ndkVersion = flutter.ndkVersion

    compileOptions {
        isCoreLibraryDesugaringEnabled = true
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    defaultConfig {
        applicationId = "com.kidguard.parent"
        minSdk = maxOf(flutter.minSdkVersion, 23)
        targetSdk = flutter.targetSdkVersion
        // Monotone versionCode formula: buildNumber * 1000 (+ abiOffset for split APKs)
        // Guarantees strictly increasing upgrades from v3.2.7-universal (19), v3.2.7-arm64 (2019),
        // and v3.2.7-x86_64 (4019) to BOTH v3.3.0-universal (20000) and v3.3.0-arm64 (20002),
        // as well as future switching between split and universal!
        versionCode = flutter.versionCode * 1000
        versionName = flutter.versionName
    }

    signingConfigs {
        create("release") {
            if (keystorePropertiesFile.exists()) {
                keyAlias = keystoreProperties.getProperty("keyAlias")
                keyPassword = keystoreProperties.getProperty("keyPassword")
                storeFile = file(keystoreProperties.getProperty("storeFile"))
                storePassword = keystoreProperties.getProperty("storePassword")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
            signingConfig = if (keystorePropertiesFile.exists()) {
                signingConfigs.getByName("release")
            } else {
                signingConfigs.getByName("debug")
            }
        }
    }

    lint {
        checkReleaseBuilds = false
        abortOnError = false
    }
}

// Override Flutter's default split-per-abi +1000/+2000/+4000 offset using the modern AGP 8+/9+
// Variant API so split & universal share the exact monotone buildNumber * 1000 + {0,1,2,4} ladder.
androidComponents {
    onVariants { variant ->
        val baseCode = flutter.versionCode * 1000
        val abiOffsets = mapOf(
            "armeabi-v7a" to 1,
            "arm64-v8a" to 2,
            "x86_64" to 4
        )
        variant.outputs.forEach { output ->
            val abiFilter = output.filters
                .find { it.filterType == com.android.build.api.variant.FilterConfiguration.FilterType.ABI }
                ?.identifier
            val offset = abiOffsets[abiFilter] ?: 0
            output.versionCode.set(baseCode + offset)
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget = org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17
    }
}

flutter {
    source = "../.."
}

dependencies {
    coreLibraryDesugaring("com.android.tools:desugar_jdk_libs:2.1.4")
}
