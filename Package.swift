// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "BatteryTime",
    platforms: [.macOS(.v12)],
    targets: [
        // Pure logic (no UI, no hardware access): formatting, translations, version
        // comparison, battery date decoding. Covered by unit tests.
        .target(
            name: "BatteryCore",
            path: "Sources/BatteryCore"
        ),
        // The menu bar app itself.
        .executableTarget(
            name: "BatteryTime",
            dependencies: ["BatteryCore"],
            path: "Sources/BatteryTime"
        ),
        .testTarget(
            name: "BatteryCoreTests",
            dependencies: ["BatteryCore"],
            path: "Tests/BatteryCoreTests"
        ),
    ]
)
