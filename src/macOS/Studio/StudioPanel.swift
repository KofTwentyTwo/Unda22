/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#if os(macOS)
import Foundation
import SwiftUI

/// The host queues commands on its render owner. Opening this view never plays audio.
struct StudioPanel: View {
    struct Intent: Equatable, Sendable {
        private(set) var tone: UInt64
        private var duration: Int
        var minutes: Int {
            get { duration }
            set { if (0...240).contains(newValue) { duration = newValue } }
        }

        init?(tone: UInt64, minutes: Int) {
            guard (0...240).contains(minutes),
                  (0..<8).allSatisfy({ ((tone >> (8 * $0)) & 255) <= 100 }) else { return nil }
            self.tone = tone
            self.duration = minutes
        }

        private init() {
            tone = 0x3232323232323232
            duration = 0
        }

        static let original = Intent()

        subscript(index: Int) -> Int {
            get { (0..<8).contains(index) ? Int((tone >> (8 * index)) & 0xff) : 0 }
            set {
                guard (0..<8).contains(index), (0...100).contains(newValue) else { return }
                let shift = index * 8
                tone = (tone & ~(UInt64(255) << shift)) | (UInt64(newValue) << shift)
            }
        }
    }

    private static let fields = ["Energy", "Melody", "Warmth", "Depth", "Complexity",
                                 "Evolution", "Emotion", "Familiarity"]
    private static let factory: [String: UInt64] = [
        "Blue Hour": Intent.original.tone,
        "Midnight Protocol": 0x441c3a4a4e2c1a46,
        "Solar Drift": 0x30523d2441224834,
        "Deep Work": 0x563614182e461224,
        "Afterglow": 0x4742272144553a1f,
        "Momentum": 0x383e414c36302e54,
        "Event Horizon": 0x18105641591c2640,
        "Zero Gravity": 0x4a3f1e0e524c2910,
    ]

    let status: String
    let library: URL
    let apply: (Intent) throws -> Void
    let newJourney: () throws -> Void
    @State private var draft: Intent
    @State private var current: Intent
    @State private var previous: Intent?
    @State private var variations: [String: UInt64] = [:]
    @State private var selection = ""
    @State private var name = ""
    @State private var warning = ""
    @State private var writable = false
    @State private var confirming = false

    init(current: Intent, status: String, library: URL,
         apply: @escaping (Intent) throws -> Void, newJourney: @escaping () throws -> Void) {
        self.status = status
        self.library = library
        self.apply = apply
        self.newJourney = newJourney
        _draft = State(initialValue: current)
        _current = State(initialValue: current)
    }

    var body: some View {
        Form {
            Text(status)
            if !warning.isEmpty { Text(warning).foregroundStyle(.red) }
            Menu("Recall sound") {
                ForEach(Self.factory.keys.sorted() + variations.keys.sorted(), id: \.self) { key in
                    Button(key) {
                        guard let tone = Self.factory[key] ?? variations[key] else { return }
                        selection = key
                        name = key
                        if let next = Intent(tone: tone, minutes: draft.minutes) { draft = next }
                    }
                }
            }
            TextField("Variation name", text: $name)
            HStack {
                Button("Save copy") { change(replace: false) }
                Button("Update") { change(replace: true) }.disabled(variations[selection] == nil)
                Button("Remove") { change(replace: true, remove: true) }.disabled(variations[selection] == nil)
            }.disabled(!writable)
            ForEach(Self.fields.indices, id: \.self) { index in
                Stepper(value: Binding(get: { draft[index] }, set: { draft[index] = $0 }), in: 0...100) {
                    Text("\(Self.fields[index])  \(draft[index])")
                }
            }
            Menu("Duration") {
                ForEach([0, 25, 45, 60, 90, 120], id: \.self) { minutes in
                    Button(minutes == 0 ? "Endless" : "\(minutes) min") { draft.minutes = minutes }
                }
            }
            Stepper(value: $draft.minutes, in: 0...240) {
                Text(draft.minutes == 0 ? "Endless" : "\(draft.minutes) minutes total")
            }
            HStack {
                Button("Apply") { submit(draft) }
                Button("Undo") { if let previous { submit(previous) } }.disabled(previous == nil)
                Button("Reset") { let minutes = draft.minutes; draft = .original; draft.minutes = minutes }
                Button("Continue") { var next = current; next.minutes = 0; submit(next) }
            }
            Button("New Journey…") { confirming = true }
                .confirmationDialog("Discard this session?", isPresented: $confirming) {
                    Button("Start paused", role: .destructive) {
                        do {
                            try newJourney()
                            current.minutes = 0
                            draft = current
                            previous = nil
                        } catch { warning = error.localizedDescription }
                    }
                }
        }
        .padding()
        .onAppear(perform: load)
    }

    private func submit(_ intent: Intent) {
        do {
            try apply(intent)
            previous = current
            current = intent
            draft = intent
            warning = ""
        } catch { warning = error.localizedDescription }
    }

    private struct Preset: Codable {
        let version: Int
        let name: String
        let tone: [String: Int]
    }

    private func load() {
        do {
            var loaded = [String: UInt64]()
            if FileManager.default.fileExists(atPath: library.path) {
                let size = try library.resourceValues(forKeys: [.fileSizeKey]).fileSize
                guard let size, size <= 131072 else { throw CocoaError(.fileReadTooLarge) }
                let list = try JSONDecoder().decode([Preset].self, from: Data(contentsOf: library))
                guard list.count <= 128 else { throw CocoaError(.fileReadCorruptFile) }
                for item in list {
                    guard item.version == 1, item.tone.count == 8, available(item.name, in: loaded)
                    else { throw CocoaError(.fileReadCorruptFile) }
                    var intent = Intent.original
                    for (index, field) in Self.fields.enumerated() {
                        guard let value = item.tone[field.lowercased()], (0...100).contains(value)
                        else { throw CocoaError(.fileReadCorruptFile) }
                        intent[index] = value
                    }
                    loaded[item.name] = intent.tone
                }
            }
            variations = loaded
            writable = true
        } catch {
            writable = false
            warning = "Move the incompatible variations file aside to create a new library."
        }
    }

    private func available(_ key: String, in items: [String: UInt64]) -> Bool {
        !key.isEmpty && key.utf16.count <= 48 && key == key.trimmingCharacters(in: .whitespacesAndNewlines)
            && key.rangeOfCharacter(from: .controlCharacters) == nil
            && !(Self.factory.keys.sorted() + items.keys.sorted()).contains { $0.caseInsensitiveCompare(key) == .orderedSame }
    }

    private func change(replace: Bool, remove: Bool = false) {
        var updated = variations
        if replace { guard updated.removeValue(forKey: selection) != nil else { return } }
        if !remove {
            guard updated.count < 128, available(name, in: updated) else {
                warning = "Use a unique name of 1–48 characters. Keep up to 128 variations."
                return
            }
            updated[name] = draft.tone
        }
        do {
            let list = try updated.map { key, tone in
                guard let intent = Intent(tone: tone, minutes: 0) else { throw CocoaError(.fileReadCorruptFile) }
                let fields = Self.fields.enumerated().map { ($1.lowercased(), intent[$0]) }
                return Preset(version: 1, name: key, tone: Dictionary(uniqueKeysWithValues: fields))
            }
            try FileManager.default.createDirectory(at: library.deletingLastPathComponent(), withIntermediateDirectories: true)
            try JSONEncoder().encode(list).write(to: library, options: .atomic)
            variations = updated
            selection = remove ? "" : name
            warning = ""
        } catch { warning = error.localizedDescription }
    }
}
#endif
