// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import SwiftUI
import UndaEclipse

/// Keep native full-screen transitions scoped to the player, not the external visual window.
private struct PlayerWindow: NSViewRepresentable {
   let state: Player

   func makeNSView(context: Context) -> WindowAnchor {
      let anchor = WindowAnchor()
      anchor.state = state
      return anchor
   }

   func updateNSView(_ view: WindowAnchor, context: Context) {}

   final class WindowAnchor: NSView {
      weak var state: Player?

      override func viewDidMoveToWindow() {
         super.viewDidMoveToWindow()
         state?.window = window
      }
   }
}

private struct MainPlayer: View {
   @Bindable var state: Player
   @AppStorage("theme") private var theme = "System"

   var body: some View {
      Console(state: state)
         .frame(minWidth: 400, minHeight: 460)
         .background(PlayerWindow(state: state))
         .onReceive(NotificationCenter.default.publisher(for: NSWindow.didEnterFullScreenNotification)) { event in
            if event.object as? NSWindow === state.window { state.fullScreen = true }
         }
         .onReceive(NotificationCenter.default.publisher(for: NSWindow.didExitFullScreenNotification)) { event in
            if event.object as? NSWindow === state.window { state.fullScreen = false }
         }
         .onChange(of: theme, initial: true) { _, value in
            NSApp.appearance = value == "System" ? nil : NSAppearance(named: value == "Dark" ? .darkAqua : .aqua)
         }
         .sheet(item: $state.panel) { page in
            Panels(state: state, initial: page)
         }
   }
}

@main
struct Unda22App: App {
   @State private var player = Player()
   @Environment(\.openWindow) private var openWindow

   private static let mark: NSImage = {
      let renderer = ImageRenderer(content: AnyView(Horizon().foregroundStyle(.black).frame(width: 21, height: 21)))
      renderer.scale = 2
      let image = renderer.nsImage ?? NSImage()
      image.isTemplate = true
      return image
   }()

   var body: some Scene {
      Window("Unda22", id: "player") {
         MainPlayer(state: player)
      }
      .defaultSize(width: 958, height: 542)
      .commands { commands }

      Window("Blue Hour", id: "display") {
         Group {
            if player.visual == .off {
               Text("Visuals off").foregroundStyle(.white)
            }
            else {
               Console(state: player).instrument
            }
         }
         .frame(minWidth: 360, minHeight: 220)
         .frame(maxWidth: .infinity, maxHeight: .infinity)
         .background(.black)
      }

      MenuBarExtra {
         VStack(spacing: 0) {
            Console(state: player, compact: true)
            Divider()
            HStack {
               Button("Show Unda22") { showPlayer() }
               Spacer()
               Button("Quit Unda22") { NSApp.terminate(nil) }
            }.buttonStyle(.plain).padding()
         }.frame(width: 350)
      } label: {
         Image(nsImage: Self.mark).accessibilityLabel("Unda22")
      }.menuBarExtraStyle(.window)
   }

   private func showPlayer(_ panel: Panel? = nil) {
      openWindow(id: "player")
      NSApp.activate()
      if let panel { player.panel = panel }
   }

   @CommandsBuilder private var commands: some Commands {
      CommandGroup(replacing: .appInfo) {
         Button("About Unda22") { showPlayer(.about) }
      }
      CommandGroup(replacing: .appSettings) {
         Button("Settings…") { showPlayer(.settings) }.keyboardShortcut(",")
      }
      CommandMenu("Playback") {
         Button(player.transport) { player.toggle() }.keyboardShortcut("p")
         Button(player.volume == 0 ? "Unmute" : "Mute") { player.mute() }.keyboardShortcut("u")
         Divider()
         Button(player.music.holdLabel) { player.toggleHold() }
            .keyboardShortcut("h", modifiers: [.command, .shift]).disabled(player.music.moving)
         Button(player.music.moving ? "Move queued" : "Move on") { player.choose(.move) }
            .keyboardShortcut(.rightArrow, modifiers: .command).disabled(player.music.moving)
         Picker("Listening mode", selection: Binding(get: { player.music.selected }, set: { player.choose($0) })) {
            ForEach(Choice.modes, id: \.self) { Text($0.title).tag($0) }
         }
         Divider()
         Button("Listening guide") { showPlayer(.guide) }.keyboardShortcut("g")
         Button("Activity log") { showPlayer(.log) }.keyboardShortcut("l")
      }
      CommandMenu("Visuals") {
         Picker("Visuals", selection: $player.visual) {
            ForEach(Visual.allCases, id: \.self) { Text($0.rawValue).tag($0) }
         }.pickerStyle(.inline)
         Divider()
         Button(player.fullScreen ? "Exit full screen" : "Full screen") { player.toggleFullScreen() }
            .disabled(player.window == nil || player.visual == .off && !player.fullScreen)
         Button("Open visual window") { openWindow(id: "display") }.disabled(player.visual == .off)
      }
      CommandGroup(replacing: .help) {
         Button("Unda22 Support") { showPlayer(.support) }
      }
   }
}
