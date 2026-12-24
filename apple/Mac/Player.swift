// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import CoreAudio
import MediaPlayer
import SwiftUI
import UndaApple

@MainActor
final class Player: ObservableObject {
   @Published var state = PlaybackState()
   @Published var volume = 0.4 { didSet { audio.volume(Float(volume)) } }
   @Published var eclipse = true
   let rate: UInt32 = CommandLine.arguments.contains("--48k") ? 48000 : 96000
   private lazy var audio = Playback(rate: rate) { [weak self] snapshot in
      guard let self else { return }
      if self.state.playing != snapshot.playing {
         MPNowPlayingInfoCenter.default().playbackState = snapshot.playing ? .playing : .paused
      }
      self.state = snapshot
   }

   init() {
      let output = audio
      var address = AudioObjectPropertyAddress(
         mSelector: kAudioHardwarePropertyDefaultOutputDevice,
         mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
      let status = AudioObjectAddPropertyListenerBlock(
         AudioObjectID(kAudioObjectSystemObject), &address, nil
      ) { _, _ in output.routeChanged() }
      if status != noErr { state.message = "Output monitoring unavailable" }
      monitored = status == noErr
      let workspace = NSWorkspace.shared.notificationCenter
      for name in [NSWorkspace.willSleepNotification, NSWorkspace.didWakeNotification] {
         workspace.addObserver(forName: name, object: nil, queue: nil) { _ in output.routeChanged() }
      }
      let remote = MPRemoteCommandCenter.shared()
      remote.playCommand.addTarget { [weak self] _ in
         Task { @MainActor in self?.play() }
         return .success
      }
      remote.pauseCommand.addTarget { _ in output.pause(); return .success }
      remote.togglePlayPauseCommand.addTarget { [weak self] _ in
         Task { @MainActor in self?.toggle() }
         return .success
      }
   }

   private var monitored = false

   func play() {
      guard monitored else { return }
      MPNowPlayingInfoCenter.default().nowPlayingInfo = [
         MPMediaItemPropertyTitle: "Blue Hour", MPMediaItemPropertyArtist: "Unda22",
         MPNowPlayingInfoPropertyIsLiveStream: true
      ]
      audio.play()
   }

   func toggle() {
      if state.playing { audio.pause() } else { play() }
   }

   func request(_ action: UInt32) { audio.direct(action) }
}

struct Controls: View {
   @ObservedObject var player: Player

   var body: some View {
      VStack(alignment: .leading, spacing: 12) {
         HStack {
            Button(player.state.playing ? "Pause" : "Play") { player.toggle() }
               .keyboardShortcut(.space, modifiers: [])
               .buttonStyle(.borderedProminent)
            Slider(value: $player.volume, in: 0...1) { Text("Volume") }
               .accessibilityValue(Text("\(Int(player.volume * 100)) percent"))
         }
         HStack {
            Button(player.state.holding ? "Release" : "Stay here") {
               player.request(player.state.holding ? 2 : 1)
            }.keyboardShortcut("h", modifiers: [.command, .shift])
            Button("Move on") { player.request(3) }.keyboardShortcut("m", modifiers: [.command, .shift])
         }.disabled(!player.state.playing)
         if ua_supports(4) != 0 {
            Picker("Mode", selection: Binding(
               get: { player.state.pending ?? player.state.mode },
               set: { player.request($0) }
            )) {
               Text("Flow").tag(UInt32(4))
               Text("Deep Focus").tag(UInt32(5))
               if ua_supports(6) != 0 { Text("Less melody").tag(UInt32(6)) }
            }.disabled(!player.state.playing)
         }
         Toggle("Eclipse", isOn: $player.eclipse)
         Text(player.state.message).font(.callout)
         if player.state.lateCallbacks > 0 {
            Text("Long output callback gaps: \(player.state.lateCallbacks)").font(.caption)
         }
         Text("\(player.rate / 1000) kHz source · \(player.state.frame / UInt64(player.rate)) s")
            .monospacedDigit().foregroundStyle(.secondary)
      }
   }
}

struct MenuPlayer: View {
   @Environment(\.openWindow) private var openWindow
   @ObservedObject var player: Player

   var body: some View {
      VStack(alignment: .leading) {
         Controls(player: player)
         Divider()
         Button("Show Unda22") {
            openWindow(id: "player")
            NSApp.activate(ignoringOtherApps: true)
         }
         Button("Quit Unda22") { NSApp.terminate(nil) }.keyboardShortcut("q")
      }.padding().frame(width: 320)
   }
}

@main
struct Unda22App: App {
   @StateObject private var player = Player()

   var body: some Scene {
      Window("Unda22", id: "player") {
         VStack(spacing: 0) {
            if player.eclipse {
               Sky(motion: player.state.motion)
                  .frame(minHeight: 210).accessibilityHidden(true)
            }
            VStack(alignment: .leading, spacing: 14) {
               Text("Blue Hour").font(.title.bold())
               Controls(player: player)
            }.padding(22)
         }.frame(minWidth: 400)
      }.defaultSize(width: 640, height: 580)
      MenuBarExtra("Unda22", systemImage: "moon.circle") {
         MenuPlayer(player: player)
      }.menuBarExtraStyle(.window)
   }
}
