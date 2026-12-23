// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import SwiftUI
import UndaApple
import UndaEclipse

enum Panel: String, Identifiable {
   case settings = "Settings"
   case guide = "Listening guide"
   case log = "Activity log"
   case support = "Support"
   case about = "About Unda22"

   var id: String { rawValue }
}

/// Reuse the player pipeline without changing the selected scene or audio clock.
private struct EclipseHeader: View {
   let state: Player
   @Environment(\.accessibilityReduceMotion) private var reduced
   @Environment(\.scenePhase) private var phase

   var body: some View {
      ZStack {
         Color(rgb: 0x101126)
         if let renderer = Renderer.shared {
            TimelineView(.animation(minimumInterval: 1.0 / 15, paused: reduced || phase != .active || state.playing)) { tick in
               Sky(renderer: renderer, visual: .sky, feed: state.display, time: state.playing ? nil : tick.date.timeIntervalSinceReferenceDate)
            }
         }
         LinearGradient(colors: [.black.opacity(0.62), .clear, .black.opacity(0.78)], startPoint: .top, endPoint: .bottom)
      }.allowsHitTesting(false).accessibilityHidden(true)
   }
}

struct Intro: View {
   let state: Player
   @Binding var visible: Bool

   var body: some View {
      ZStack {
         EclipseHeader(state: state).ignoresSafeArea()
         VStack(spacing: 8) {
            signature
            Spacer()
            Text("Endless music for your flow state.").font(.headline)
            Text(buildLabel).font(.caption.monospacedDigit())
            Button("Skip") { visible = false }.buttonStyle(.bordered).keyboardShortcut(.cancelAction)
         }.padding(30).foregroundStyle(.white)
      }
      .task {
         try? await Task.sleep(for: .seconds(1.3))
         visible = false
      }
   }
}

var buildLabel: String {
   let info = Bundle.main.infoDictionary ?? [:]
   let version = info["CFBundleShortVersionString"] as? String ?? "Local"
   let build = info["CFBundleVersion"] as? String ?? "Preview"
   return "Version \(version) · Build \(build)"
}

@MainActor private var signature: some View {
   HStack(spacing: 12) {
      Horizon().frame(width: 46, height: 46).foregroundStyle(Color(rgb: 0xF5BB79))
      Text("Unda22").font(.largeTitle.weight(.semibold))
   }
}

struct Panels: View {
   let state: Player
   let initial: Panel
   @Environment(\.dismiss) private var dismiss
   @AppStorage("theme") private var theme = "System"
   @AppStorage("splash") private var splash = true
   @AppStorage("dj") private var showNotes = true
   @AppStorage("quality") private var quality = 96000
   private let project = "https://git.kof22.com/KofTwentyTwo/Unda22"

   @State private var path: [Panel] = []

   var body: some View {
      let panel = path.last ?? initial
      VStack(spacing: 0) {
         HStack {
            if !path.isEmpty {
               Button("Back", systemImage: "chevron.left") { path.removeLast() }.keyboardShortcut("[")
            }
            Text(panel.rawValue).font(.title3.bold())
            Spacer()
            Button("Done") { dismiss() }.keyboardShortcut(.cancelAction)
         }.padding()
         Divider()
         Form {
            switch panel {
            case .settings: settings
            case .guide: GuidePage(snapshot: state.guide, format: state.format)
            case .log: LogPage(state: state)
            case .about: about
            case .support: support
            }
         }.formStyle(.grouped).id(panel)
      }
      .frame(width: 460, height: 520)
   }

   private func show(_ panel: Panel, _ symbol: String) -> some View {
      Button {
         path.append(panel)
      } label: {
         HStack {
            Label(panel.rawValue, systemImage: symbol)
            Spacer()
            Image(systemName: "chevron.right").foregroundStyle(.secondary)
         }.contentShape(Rectangle())
      }.buttonStyle(.plain)
   }

   @ViewBuilder private var settings: some View {
      Section("Listening") {
         Picker("Listening mode", selection: Binding(get: { state.music.selected }, set: { state.choose($0) })) {
            ForEach(Choice.modes, id: \.self) { Text($0.title).tag($0) }
         }
         Toggle("DJ notes", isOn: $showNotes)
         show(.guide, "book")
      }
      Section {
         Picker("Source rate", selection: $quality) {
            Text("96 kHz · Reference").tag(96000)
            Text("48 kHz · Hi-Fi").tag(48000)
         }.pickerStyle(.radioGroup)
      } header: {
         Text("Audio quality on next launch")
      } footer: {
         Text("\(state.format)\n32-bit stereo synthesis. Core Audio converts the sample rate when it differs from your output.")
      }
      Section("Appearance") {
         Picker("Theme", selection: $theme) {
            ForEach(["System", "Light", "Dark"], id: \.self) { Text($0) }
         }
         Toggle("Show splash at startup", isOn: $splash)
      }
      Section("Information") {
         show(.log, "waveform.path.ecg")
         show(.support, "questionmark.circle")
         show(.about, "info.circle")
         link("Website", "globe", "https://unda22.com/")
      }
   }

   @ViewBuilder private var support: some View {
      Section("Playback") {
         Text("No sound? Check the speaker icon, app volume, device volume and the selected output. Press Play after changing outputs.")
         Text("Sleep and output changes pause the player. Check your output and volume, then press Play in Unda22.")
         Text("For audio gaps, try 48 kHz on the next launch or switch Visuals to Off. Music is generated on this device and works offline.")
         show(.log, "waveform.path.ecg")
      }
      Section {
         link("Support website", "questionmark.circle", "https://unda22.com/support")
         link("Privacy policy", "hand.raised", "https://unda22.com/privacy")
         link("Issues", "list.bullet", project + "/issues")
         link("Report an issue", "exclamationmark.bubble", project + "/issues/new")
      } footer: {
         Text("Reporting requires sign-in. Include the version and steps to reproduce. Leave out account and device identifiers.")
      }
   }

   @ViewBuilder private var about: some View {
      Section {
         EclipseHeader(state: state)
            .frame(height: 200)
            .overlay(alignment: .topLeading) { signature.foregroundStyle(.white).padding() }
            .clipShape(RoundedRectangle(cornerRadius: 12))
         Text("Endless music for your flow state.").font(.headline)
         Text("Free and open source. Music is generated privately on this device, with no connection needed for playback.")
         Text("\(buildLabel) · macOS\nEngine ABI \(ua_engine_abi()) · Core Audio · Metal").font(.subheadline)
         Text("© 2026 James Maes · KofTwentyTwo")
      }
      Section {
         link("Website", "globe", "https://unda22.com/")
         link("James Maes", "person", "https://kof22.com/about")
         link("KofTwentyTwo", "globe", "https://kof22.com/")
         link("Unda22 project", "chevron.left.forwardslash.chevron.right", project)
         link("Credits and licenses · MIT", "doc.text", project + "/src/branch/main/LICENSE")
         show(.support, "questionmark.circle")
      }
   }

   @ViewBuilder private func link(_ label: String, _ symbol: String, _ address: String) -> some View {
      if let url = URL(string: address) {
         Link(destination: url) { Label(label, systemImage: symbol) }
      }
   }
}

private struct GuidePage: View {
   @State var snapshot: Guide
   let format: String

   var body: some View {
      Section("When you opened the guide") {
         Text("Now · \(snapshot.now)").font(.headline)
         Text("Next · \(snapshot.next)")
         Text(snapshot.detail)
      }
      Section("Direct the music") {
         Text("At 120 BPM in 4/4, each bar lasts two seconds. Listen for the pluck over a moving bass in F♯ minor. Each DJ note follows four bars.")
         Text("Stay here echoes the last chord and varies the groove until Release. Cancel hold or Keep holding changes a pending request. A buffered chord can still sound.")
         Text("Move on brings a new bass line and a higher reply for eight bars. Press Play to hear changes queued while paused.")
      }
      Section("Listening modes") {
         Text("Flow plays the full arrangement. Deep Focus leaves room between the opening and closing lead notes. Less melody keeps lead downbeats.")
         Text("Changes land on the next available bar. During a hold, the last choice takes effect after Release or Move on.")
      }
      Section("Sound and meters") {
         Text("The 24 bands and both VU needles measure the signal before volume. The red range indicates a high level. Pause freezes the meters. Mute keeps time moving.")
         Text(format)
      }
   }
}

private struct LogPage: View {
   let state: Player
   @State private var frozen = ActivityLog()
   @State private var follow = true
   @State private var errors = false
   @State private var result = ""

   var body: some View {
      let rows = (follow ? state.log : frozen).visible(errorsOnly: errors)
      Section {
         Toggle("Follow", isOn: $follow).onChange(of: follow) { _, value in
            if !value { frozen = state.log }
         }
         Toggle("Errors only", isOn: $errors)
         HStack {
            Button("Copy visible entries", systemImage: "doc.on.doc") {
               let pasteboard = NSPasteboard.general
               pasteboard.clearContents()
               let copied = pasteboard.setString(rows.map(\.line).joined(separator: "\n"), forType: .string)
               result = copied ? "Copied \(rows.count)" : "Copy failed"
            }.disabled(rows.isEmpty)
            Text(result).foregroundStyle(.secondary)
         }.onChange(of: rows.map(\.id)) { result = "" }
      } footer: {
         Text("Only the entries shown below are copied. Review them before sharing.")
      }
      Section("This session · newest first") {
         if rows.isEmpty { Text(errors ? "No errors this session" : "No activity yet") }
         ForEach(rows) { row in
            Text(row.line).font(.callout.monospacedDigit()).textSelection(.enabled)
         }
      }
   }
}
