plugins {
    application
}

layout.buildDirectory.set(rootProject.layout.buildDirectory.dir("module-builds/verification"))

repositories {
    mavenCentral()
}

dependencies {
    implementation("org.ow2.asm:asm:9.7.1")
    implementation("org.ow2.asm:asm-tree:9.7.1")
}

java {
    toolchain {
        languageVersion.set(JavaLanguageVersion.of(21))
    }
}

application {
    mainClass.set("mikohime.verify.ArtifactVerifier")
}

tasks.named<JavaExec>("run") {
    dependsOn(rootProject.tasks.named("assembleWindowsDistribution"))
    args(
        rootProject.layout.projectDirectory.asFile.absolutePath,
        rootProject.layout.projectDirectory.dir("reference/original-binaries").asFile.absolutePath,
        rootProject.layout.buildDirectory.dir("dist/windows/mikohime").get().asFile.absolutePath,
        rootProject.layout.buildDirectory.file("reports/equivalence-report.json").get().asFile.absolutePath,
    )
}

tasks.register<JavaExec>("verifyLinuxNatives") {
    group = "verification"
    description = "Loads the packaged LWJGL and JInput JNI libraries on a Linux host."
    dependsOn(rootProject.tasks.named("assembleLinuxDistribution"))
    classpath = sourceSets["main"].runtimeClasspath
    mainClass.set("mikohime.verify.LinuxNativeVerifier")
    args(rootProject.layout.buildDirectory.dir("dist/linux/mikohime").get().asFile.absolutePath)
    onlyIf {
        System.getProperty("os.name") == "Linux"
    }
}

// Java 28-only additions. Neither jar enters the legacy launch classpaths.
val runtime28 = tasks.register<JavaCompile>("compileRuntime28") {
    source(fileTree(rootProject.file("java28")) { include("**/*.java") })
    classpath = rootProject.files(rootProject.fileTree("reference/original-binaries") { include("*.jar") })
    destinationDirectory.set(layout.buildDirectory.dir("runtime28"))
    options.release.set(21)
}
// Instrument the rebuilt LWJGL classes used by this distribution. Keep the overlay
// in a separate output tree so the ordinary runtime remains uninstrumented.
val overlay28 = tasks.register<JavaExec>("diagnosticOverlay") {
    val lwjgl = rootProject.layout.buildDirectory.file("staging/rebuilt/lwjgl.jar")
    val output = layout.buildDirectory.dir("overlay28")
    dependsOn(rootProject.tasks.named("copyRebuiltJars"))
    inputs.file(lwjgl)
    outputs.dir(output)
    classpath = sourceSets["main"].runtimeClasspath
    mainClass.set("mikohime.verify.DiagnosticOverlay")
    args(lwjgl.get().asFile,output.get().asFile)
}
tasks.register<Jar>("logging28") {
    archiveFileName.set("logging.jar")
    destinationDirectory.set(rootProject.layout.buildDirectory.dir("java28"))
    from(runtime28) { include("**/Logging.class") }
    manifest.attributes["Premain-Class"] = "mikohime.runtime.Logging"
    isPreserveFileTimestamps = false
    isReproducibleFileOrder = true
}
tasks.register<Jar>("diagnostics28") {
    archiveFileName.set("diagnostics.jar")
    destinationDirectory.set(rootProject.layout.buildDirectory.dir("java28"))
    from(runtime28) { include("**/Telemetry*.class") }
    from(overlay28)
    // LWJGL seals its packages. The diagnostic variant must contain the complete library.
    dependsOn(rootProject.tasks.named("copyRebuiltJars"))
    from(zipTree(rootProject.layout.buildDirectory.file("staging/rebuilt/lwjgl.jar"))) {
        exclude("org/lwjgl/openal/AL10.class","org/lwjgl/opengl/Display.class","org/lwjgl/opengl/WindowsDisplay.class",
            "org/lwjgl/opengl/LinuxDisplay.class","META-INF/MANIFEST.MF")
    }
    manifest.attributes["Sealed"] = "true"
    isPreserveFileTimestamps = false
    isReproducibleFileOrder = true
}
