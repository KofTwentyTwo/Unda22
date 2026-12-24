// swift-tools-version: 6.0
// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PackageDescription

let package = Package(
   name: "Unda22",
   platforms: [.macOS(.v14), .iOS(.v17)],
   products: [
      .library(name: "UndaApple", targets: ["UndaApple"]),
      .library(name: "UndaEclipse", targets: ["UndaEclipse"]),
      .executable(name: "Unda22Mac", targets: ["Unda22Mac"])
   ],
   targets: [
      .target(name: "UndaApple", path: ".",
              exclude: ["apple/Eclipse", "apple/Mac", "apple/Tests", "apple/Info.plist",
                        "docs", "tests", "tools", "src/cli", "src/windows"],
              sources: ["src/engine/engine.cpp", "apple/Bridge/Bridge.cpp"],
              publicHeadersPath: "apple/Bridge/include",
              cxxSettings: [.headerSearchPath("include")]),
      .target(name: "UndaEclipse", path: "apple/Eclipse", resources: [.copy("Eclipse.metal.txt")]),
      .executableTarget(name: "Unda22Mac", dependencies: ["UndaApple", "UndaEclipse"],
                        path: "apple/Mac"),
      .testTarget(name: "AppleTests", dependencies: ["UndaApple", "UndaEclipse", "Unda22Mac"],
                  path: "apple/Tests")
   ],
   cxxLanguageStandard: .cxx20
)
