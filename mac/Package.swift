// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "BinaryRulezOneRing",
    platforms: [.macOS(.v13)],
    targets: [
        .executableTarget(name: "BinaryRulezOneRing", path: "Sources/BinaryRulezOneRing"),
        .testTarget(name: "BinaryRulezOneRingTests", dependencies: ["BinaryRulezOneRing"], path: "Tests/BinaryRulezOneRingTests"),
    ]
)
