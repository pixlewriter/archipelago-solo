// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "HitmanSolo",
    platforms: [.macOS(.v15)],
    targets: [
        .target(name: "SoloCore"),
        .executableTarget(name: "SoloApp", dependencies: ["SoloCore"]),
        .testTarget(name: "SoloCoreTests", dependencies: ["SoloCore", "SoloApp"]),
    ]
)
