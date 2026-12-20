// swift-tools-version: 5.9
import PackageDescription
let package = Package(name: "DeskGridMac", platforms: [.macOS(.v14)], targets: [
    .target(name: "DeskGridCore", resources: [.copy("fixtures.json")]),
    .executableTarget(name: "DeskGrid", dependencies: ["DeskGridCore"]),
    .executableTarget(name: "Checks", dependencies: ["DeskGridCore"], path: "Tests/DeskGridCoreTests")
])
