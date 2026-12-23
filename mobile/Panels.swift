// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import SwiftUI
import UIKit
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
   let state: PlayerState
   @Environment(\.accessibilityReduceMotion) private var reduced
   @Environment(\.scenePhase) private var phase

   var body: some View {
      ZStack {
         Color(rgb: 0x101126)
         if state.graphics, let makeView = state.makeView {
            TimelineView(.animation(minimumInterval: 1.0 / 15, paused: reduced || phase != .active)) { tick in
               Display(create: { makeView(true) }, visual: .sky, instant: tick.date)
            }
         }
         LinearGradient(colors: [.black.opacity(0.62), .clear, .black.opacity(0.78)], startPoint: .top, endPoint: .bottom)
      }.allowsHitTesting(false).accessibilityHidden(true)
   }
}

struct Intro: View {
   let state: PlayerState
   @Binding var visible: Bool

   var body: some View {
      ZStack {
         EclipseHeader(state: state).ignoresSafeArea()
         VStack(spacing: 8) {
            signature
            Spacer()
            Text("Endless music for your flow state.").font(.headline)
            Text(buildLabel).font(.caption.monospacedDigit())
            Button("Skip") { visible = false }.frame(minWidth: 100, minHeight: 48).keyboardShortcut(.cancelAction)
         }.padding().foregroundStyle(.white)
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
   @Bindable var state: PlayerState
   let initial: Panel
   @Environment(\.dismiss) private var dismiss
   @AppStorage("theme") private var theme = "System"
   @AppStorage("splash") private var splash = true
   @AppStorage("dj") private var dj = true
   @AppStorage("quality") private var quality = 96000
   private let project = "https://git.kof22.com/KofTwentyTwo/Unda22"

   var body: some View {
      NavigationStack {
         page(initial)
            .navigationDestination(for: Panel.self) { page($0) }
      }
   }

   private func page(_ panel: Panel) -> some View {
      List {
         switch panel {
         case .settings: settings
         case .guide: GuidePage(snapshot: state.guide, format: state.format)
         case .log: LogPage(state: state)
         case .about: about
         case .support: support
         }
      }
      .navigationTitle(panel.rawValue).navigationBarTitleDisplayMode(.inline)
      .toolbar {
         ToolbarItem(placement: .confirmationAction) {
            Button("Done") { dismiss() }.keyboardShortcut(.cancelAction)
         }
      }
   }

   @ViewBuilder private var settings: some View {
      Section("Listening") {
         Picker("Listening mode", selection: Binding(get: { state.music.selected }, set: { state.choose($0) })) {
            ForEach(Choice.modes, id: \.self) { Text($0.title).tag($0) }
         }
         Toggle("DJ notes", isOn: $dj)
         NavigationLink(value: Panel.guide) { Label("Listening guide", systemImage: "book") }
      }
      Section {
         Picker("Source rate", selection: $quality) {
            Text("96 kHz · Reference").tag(96000)
            Text("48 kHz · Hi-Fi").tag(48000)
         }.pickerStyle(.inline).labelsHidden()
      } header: {
         Text("Audio quality on next launch")
      } footer: {
         Text("\(state.format)\n32-bit stereo synthesis. iOS converts the sample rate when it differs from your output.")
      }
      Section("Appearance") {
         Picker("Theme", selection: $theme) {
            ForEach(["System", "Light", "Dark"], id: \.self) { Text($0) }
         }
         Toggle("Show splash at startup", isOn: $splash)
      }
      Section("Information") {
         NavigationLink(value: Panel.log) { Label("Activity log", systemImage: "waveform.path.ecg") }
         NavigationLink(value: Panel.support) { Label("Support", systemImage: "questionmark.circle") }
         NavigationLink(value: Panel.about) { Label("About Unda22", systemImage: "info.circle") }
         link("Website", "globe", "https://unda22.com/")
      }
   }

   @ViewBuilder private var support: some View {
      Section("Playback") {
         Text("No sound? Check the speaker icon, app volume, device volume and the selected output. Press Play after changing outputs.")
         Text("A phone call can interrupt playback. Tap Cancel resume to stay paused when the call ends.")
         Text("For audio gaps, try 48 kHz on the next launch or switch Visuals to Off. Music is generated on this device and works offline.")
         NavigationLink("Activity log", value: Panel.log)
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
         signature.foregroundStyle(.white)
            .frame(maxWidth: .infinity, minHeight: 220, alignment: .topLeading)
            .listRowBackground(EclipseHeader(state: state))
         Text("Endless music for your flow state.").font(.headline)
         Text("Free and open source. Music is generated privately on this device, with no connection needed for playback.")
         Text("\(buildLabel)\nEngine ABI \(ua_engine_abi()) · Core Audio · Metal").font(.subheadline)
         Text("© 2026 James Maes · KofTwentyTwo")
      }
      Section {
         link("Website", "globe", "https://unda22.com/")
         link("James Maes", "person", "https://kof22.com/about")
         link("KofTwentyTwo", "globe", "https://kof22.com/")
         link("Unda22 project", "chevron.left.forwardslash.chevron.right", project)
         link("Credits and licenses · MIT", "doc.text", project + "/src/branch/main/LICENSE")
         NavigationLink("Support", value: Panel.support)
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
         Text("The 24 bands and both VU needles measure the signal before volume. A red reading shows level, not necessarily clipping. Pause freezes the meters. Mute keeps time moving.")
         Text(format)
      }
   }
}

private struct LogPage: View {
   let state: PlayerState
   @State private var frozen: [Entry] = []
   @State private var follow = true
   @State private var errors = false

   var body: some View {
      let entries = (follow ? state.log : frozen).filter { !errors || $0.error }
      Section {
         Toggle("Follow", isOn: $follow).onChange(of: follow) { _, value in
            if !value { frozen = state.log }
         }
         Toggle("Errors only", isOn: $errors)
      }
      Section {
         Button("Copy visible entries", systemImage: "doc.on.doc") {
            UIPasteboard.general.string = entries.reversed().map { "\($0.clock)   \($0.message)" }.joined(separator: "\n")
         }.disabled(entries.isEmpty)
      } footer: {
         Text("Only the entries shown below are copied. Review them before sharing.")
      }
      Section("This session · newest first") {
         if entries.isEmpty { Text(errors ? "No errors this session" : "No activity yet") }
         ForEach(entries.reversed()) { entry in
            VStack(alignment: .leading, spacing: 4) {
               Text(entry.clock).font(.caption.monospacedDigit()).foregroundStyle(.secondary)
               Text(entry.message).font(.callout).textSelection(.enabled)
            }.accessibilityElement(children: .combine)
         }
      }
   }
}
