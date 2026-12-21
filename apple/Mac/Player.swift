// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import CoreAudio
import MediaPlayer
import SwiftUI
import UndaApple
import UndaEclipse

@MainActor
final class Player: ObservableObject {
   @Published var state = PlaybackState()
   let deck = Deck()
   private lazy var meter = Meter(rate: Int(rate))
   private var history: [Float] = []
   let rate: UInt32 = CommandLine.arguments.contains("--48k") || UserDefaults.standard.integer(forKey:"quality") == 48000 ? 48000 : 96000
   private lazy var audio = Playback(rate: rate) { [weak self] snapshot in
      guard let self else { return }
      if self.state.playing != snapshot.playing {
         MPNowPlayingInfoCenter.default().playbackState = snapshot.playing ? .playing : .paused
      }
      if self.state.frame != snapshot.frame {
         history.append(contentsOf:snapshot.samples)
         let count = rate == 96000 ? 16384 : 8192
         if history.count > count { history.removeFirst(history.count-count) }
         if deck.visual == .vu || deck.visual == .spectrum {
            deck.levels = meter.read(history, vu:deck.visual == .vu)
         }
      }
      deck.output = snapshot.outputRate
      deck.update(frame:snapshot.frame,cue:snapshot.cue,held:snapshot.holding,message:snapshot.message)
      self.state = snapshot
   }

   init() {
      let output = audio
      deck.themeChanged = { value in
         NSApp.appearance = value == "System" ? nil : NSAppearance(named:value == "Dark" ? .darkAqua : .aqua)
      }
      deck.changed = { [weak self] _ in self?.objectWillChange.send() }
      deck.rate = Int(rate)
      deck.update(frame:0,cue:0,held:false,message:"Ready")
      output.volume(Float(deck.gain))
      deck.gainChanged = { output.volume(Float($0)) }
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
         }
         HStack {
            Button(player.state.holding ? "Release" : "Stay here") {
               player.request(player.state.holding ? 2 : 1)
            }.keyboardShortcut("h", modifiers: [.command, .shift])
            Button("Move on") { player.request(3) }.keyboardShortcut("m", modifiers: [.command, .shift])
         }.disabled(!player.state.playing || player.state.boundary != nil)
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
         DeckPanel(player.deck)
         Text(player.state.message).font(.callout)
         if player.state.lateCallbacks > 0 {
            Text("Long output callback gaps: \(player.state.lateCallbacks)").font(.caption)
         }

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
      }.padding().frame(width: 350)
   }
}

struct Stage: View {
   @ObservedObject var deck: Deck
   @ObservedObject var player: Player
   var body: some View {
      switch deck.visual {
      case .sky: Sky(motion: player.state.motion).accessibilityHidden(true)
      case .off: EmptyView()
      default: Meters(deck)
      }
   }
}

@main
struct Unda22App: App {
   @StateObject private var player = Player()

   @State private var splash = UserDefaults.standard.object(forKey:"splash") as? Bool ?? true
   @Environment(\.openWindow) private var openWindow
   var body: some Scene {
      Window("Unda22", id: "player") {
         VStack(spacing: 0) {
            if player.deck.visual != .off {
               Stage(deck:player.deck,player:player).frame(minHeight:210)
            }
            VStack(alignment: .leading, spacing: 14) {
               Text("Blue Hour").font(.title.bold())
               Controls(player: player)
            }.padding(22)
         }.frame(minWidth: 400)
         .overlay { if splash { LaunchPanel($splash) } }
      }.defaultSize(width: 640, height: 660)
         .commands {
            CommandMenu("Visuals") {
               ForEach(Visual.allCases,id: \.self) { scene in
                  Button(scene.rawValue) { player.deck.visual = scene; player.objectWillChange.send() }
               }
               Button("Open visual window") { openWindow(id:"display") }
            }
         }
      Window("Blue Hour",id:"display") {
         Stage(deck:player.deck,player:player).frame(minWidth:360,minHeight:220).background(.black)
      }
      MenuBarExtra("Unda22", systemImage: "moon.circle") {
         MenuPlayer(player: player)
      }.menuBarExtraStyle(.window)
   }
}
