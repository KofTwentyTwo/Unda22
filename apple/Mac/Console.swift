// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import SwiftUI
import UndaEclipse

extension Color {
   init(rgb: Int) {
      self.init(red: Double(rgb >> 16 & 255) / 255, green: Double(rgb >> 8 & 255) / 255, blue: Double(rgb & 255) / 255)
   }
}

/// Original 48-point Unda22 horizon and waves from MainWindow.xaml.
struct Horizon: View {
   var body: some View {
      Canvas { context, size in
         let scale = min(size.width, size.height) / 48
         context.scaleBy(x: scale, y: scale)
         var path = Path()
         path.addArc(center: CGPoint(x: 24, y: 25), radius: 18, startAngle: .degrees(180), endAngle: .degrees(360), clockwise: false)
         path.move(to: CGPoint(x: 3, y: 30))
         path.addCurve(to: CGPoint(x: 28, y: 25), control1: CGPoint(x: 15, y: 30), control2: CGPoint(x: 18, y: 22))
         path.addCurve(to: CGPoint(x: 45, y: 30), control1: CGPoint(x: 34, y: 27), control2: CGPoint(x: 36, y: 30))
         path.move(to: CGPoint(x: 11, y: 37))
         path.addCurve(to: CGPoint(x: 37, y: 36), control1: CGPoint(x: 23, y: 37), control2: CGPoint(x: 25, y: 31))
         path.move(to: CGPoint(x: 19, y: 43))
         path.addLine(to: CGPoint(x: 29, y: 41))
         context.stroke(path, with: .foreground, style: StrokeStyle(lineWidth: 3.8, lineCap: .round, lineJoin: .round))
      }.aspectRatio(1, contentMode: .fit).accessibilityHidden(true)
   }
}

private struct Pill: ViewModifier {
   let palette: PlayerPalette
   @Environment(\.colorSchemeContrast) private var contrast

   func body(content: Content) -> some View {
      content.font(.subheadline.weight(.medium)).multilineTextAlignment(.center)
         .padding(.horizontal, 8).padding(.vertical, 6).frame(maxWidth: .infinity, minHeight: 38)
         .foregroundStyle(Color(rgb: palette.ink))
         .background(Color(rgb: palette.button), in: Capsule())
         .overlay(Capsule().strokeBorder(Color(rgb: palette.ink).opacity(contrast == .increased ? 0.65 : 0.17)))
         .contentShape(Capsule())
   }
}

struct Console: View {
   @Bindable var state: Player
   var compact = false
   @Environment(\.colorScheme) private var scheme
   @Environment(\.colorSchemeContrast) private var contrast
   @AppStorage("theme") private var theme = "System"
   @AppStorage("dj") private var showNotes = true
   @State private var showingSplash = UserDefaults.standard.object(forKey: "splash") as? Bool ?? true
   @AccessibilityFocusState private var focused: Target?
   private enum Target { case settings, guide, expand, collapse }
   private var palette: PlayerPalette { PlayerPalette(theme: theme, systemDark: scheme == .dark) }
   private var dark: Bool { palette.dark }
   private var surface: Color { Color(rgb: palette.surface) }
   private var ink: Color { Color(rgb: palette.ink) }
   private var accent: Color { Color(rgb: dark ? 0xEFB978 : 0x934200) }
   private var secondary: Color { contrast == .increased ? ink : Color(rgb: dark ? 0xBFCCDF : 0x495E79) }
   private var mark: Color { Color(rgb: dark ? 0xF3B670 : 0x974306) }
   private var present: Bool { state.visual != .off }
   var body: some View {
      Group {
         if compact {
            mini
         }
         else if showingSplash {
            Intro(state: state, visible: $showingSplash)
         }
         else if state.fullScreen && present {
            fullscreen
         }
         else {
            player
         }
      }
      .background(surface)
      .foregroundStyle(ink)
      .tint(accent)
      .buttonStyle(.plain)
      .onChange(of: state.fullScreen) { _, value in
         focused = value ? .collapse : (present ? .expand : .settings)
      }
   }

   private var player: some View {
      GeometryReader { space in
         let split = present && space.size.width >= 806
         let height = max(206, space.size.height - (showNotes ? 423 : 374))
         ScrollView {
            VStack(alignment: .leading, spacing: 14) {
               header
               if split {
                  HStack(spacing: 28) {
                     stage.frame(height: max(368, space.size.height - 94))
                     controls.frame(width: min(420, space.size.width * 0.42))
                  }
               }
               else {
                  if present { stage.frame(height: height) }
                  controls
               }
            }
            .frame(maxWidth: present ? .infinity : 540)
            .padding(.horizontal, 24).padding(.vertical, 18)
            .frame(maxWidth: .infinity, minHeight: space.size.height)
         }
      }
   }

   private var mini: some View {
      VStack(alignment: .leading, spacing: 12) {
         HStack {
            Text("Blue Hour").font(.headline); Spacer(); focusMenu
         }
         status
         HStack { directions }
         transport
      }
      .padding(.horizontal, 16).padding(.vertical, 12)
   }

   private var header: some View {
      HStack(spacing: 10) {
         Horizon().frame(width: 27, height: 27).foregroundStyle(mark)
         Text("Unda22").font(.subheadline.weight(.semibold)).tracking(0.45)
         Spacer(minLength: 0)
         if present && Renderer.shared != nil {
            Button {
               state.toggleFullScreen()
            } label: {
               HStack(spacing: 8) {
                  Text(state.visual.rawValue).font(.callout.weight(.medium))
                  Image(systemName: "arrow.up.left.and.arrow.down.right")
               }.frame(minWidth: 44, minHeight: 44, alignment: .trailing).contentShape(Rectangle())
            }
            .foregroundStyle(secondary).accessibilityLabel("Full screen").accessibilityValue(state.visual.rawValue)
            .accessibilityFocused($focused, equals: .expand)
         }
      }
   }

   @ViewBuilder var instrument: some View {
      if let renderer = Renderer.shared {
         Sky(renderer: renderer, visual: state.visual, feed: state.display)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(state.visual == .sky ? "Blue Hour eclipse over the lake" : state.visual.rawValue)
            .accessibilityValue(state.display.reading)
      }
      else {
         VStack(spacing: 12) {
            Horizon().frame(width: 60, height: 60).foregroundStyle(Color(rgb: 0xF3B670))
            Text("Visual unavailable. Audio still works.").font(.callout)
         }.frame(maxWidth: .infinity, maxHeight: .infinity).foregroundStyle(.white).background(Color(rgb: 0x0D1016))
      }
   }

   private var stage: some View {
      instrument.clipShape(RoundedRectangle(cornerRadius: 16, style: .continuous))
   }

   private var scenePicker: some View {
      Picker("Visuals", selection: $state.visual) {
         ForEach(Visual.allCases, id: \.self) { Text($0.rawValue).tag($0) }
      }.pickerStyle(.inline)
   }

   private var fullscreen: some View {
      VStack(spacing: 0) {
         HStack {
            Menu(state.visual.rawValue) { scenePicker }
               .menuStyle(.borderlessButton).fixedSize()
               .accessibilityLabel("Visuals").accessibilityValue(state.visual.rawValue)
            Spacer()
            Button {
               state.toggleFullScreen()
            } label: {
               Label("Exit full screen", systemImage: "arrow.down.right.and.arrow.up.left").frame(minHeight: 44)
            }
            .keyboardShortcut(.cancelAction).accessibilityFocused($focused, equals: .collapse)
         }.padding(.horizontal, 20)
         instrument.frame(maxWidth: .infinity, maxHeight: .infinity)
         if let warning = state.warning { Text(warning) }
         if !state.notice.isEmpty { Text(state.notice) }
         HStack {
            play
            Spacer()
            Text(state.clock).monospacedDigit()
            Spacer()
            volume.frame(maxWidth: 260)
         }.padding(.horizontal, 20).padding(.vertical, 8)
      }.foregroundStyle(.white).background(Color.black.ignoresSafeArea()).environment(\.colorScheme, .dark)
         .accessibilityAction(.escape) { state.toggleFullScreen() }
   }

   private var controls: some View {
      VStack(alignment: .leading, spacing: 12) {
         VStack(alignment: .leading, spacing: 5) {
            focusMenu
            Text("Blue Hour").font(.system(size: 32, weight: .semibold))
               .tracking(-0.8).accessibilityAddTraits(.isHeader)
            Text("120 BPM   ·   F♯ minor   ·   4/4").foregroundStyle(secondary)
            status
         }
         if showNotes { notes }
         actions
         Divider()
         transport
         Label(state.format, systemImage: "headphones").font(.callout).foregroundStyle(secondary)
            .fixedSize(horizontal: false, vertical: true)
      }.frame(maxWidth: .infinity, alignment: .leading)
   }

   @ViewBuilder private var status: some View {
      Text("\(state.status)  ·  \(state.clock)").monospacedDigit().foregroundStyle(secondary)
      if let warning = state.warning { Text(warning).fontWeight(.medium).foregroundStyle(accent) }
      if !state.notice.isEmpty { Text(state.notice).fontWeight(.medium).foregroundStyle(accent) }
   }

   private var focusMenu: some View {
      Menu {
         Picker("Listening mode", selection: Binding(get: { state.music.selected }, set: { state.choose($0) })) {
            ForEach(Choice.modes, id: \.self) { Text($0.title).tag($0) }
         }.pickerStyle(.inline)
      } label: {
         HStack(spacing: 6) {
            Text(state.music.mode.title.uppercased()).tracking(2.2)
            Image(systemName: "chevron.down").imageScale(.small)
         }.font(.caption.weight(.bold)).foregroundStyle(accent)
            .frame(minWidth: 68, minHeight: 24, alignment: .leading).contentShape(Rectangle())
      }.menuStyle(.borderlessButton).menuIndicator(.hidden).fixedSize().accessibilityLabel("Listening mode").accessibilityValue(state.music.mode.title)
   }

   private var notes: some View {
      Button {
         state.panel = .guide
      } label: {
         Grid(alignment: .leading, horizontalSpacing: 14, verticalSpacing: 5) {
            note("NOW", state.guide.now)
            note("NEXT", state.guide.next)
         }.fixedSize(horizontal: false, vertical: true).frame(minHeight: 44).contentShape(Rectangle())
      }.accessibilityHint("Opens the listening guide").accessibilityFocused($focused, equals: .guide)
   }

   @ViewBuilder private func note(_ key: String, _ value: String) -> some View {
      let label = Text(key).font(.caption.weight(.bold)).tracking(1.3).foregroundStyle(accent)
      let message = Text(value).font(.callout).foregroundStyle(secondary)
      GridRow(alignment: .firstTextBaseline) {
         label; message
      }
   }

   private var actions: some View {
      ViewThatFits(in: .horizontal) {
         HStack(spacing: 9) {
            directions; utilities
         }.frame(minWidth: 495)
         VStack(spacing: 8) {
            HStack(spacing: 10) { directions }
            HStack(spacing: 10) { utilities }
         }
      }
   }

   @ViewBuilder private var directions: some View {
      Button {
         state.toggleHold()
      } label: {
         Text(state.music.holdLabel).modifier(Pill(palette: palette))
      }.disabled(state.music.moving)
         .opacity(state.music.moving ? 0.48 : 1)
         .accessibilityHint("Changes the groove on the next available bar")
      Button {
         state.choose(.move)
      } label: {
         Text(state.music.moving ? "Move queued" : "Move on").modifier(Pill(palette: palette))
      }.keyboardShortcut("m", modifiers: [.command, .shift]).disabled(state.music.moving)
         .accessibilityHint("Requests a new bass line and a high reply for eight bars")
   }

   @ViewBuilder private var utilities: some View {
      Menu {
         scenePicker
         if present && Renderer.shared != nil {
            Divider()
            Button("Full screen", systemImage: "arrow.up.left.and.arrow.down.right") { state.toggleFullScreen() }
         }
      } label: {
         Label("Visuals", systemImage: "waveform").modifier(Pill(palette: palette))
      }.menuStyle(.button).buttonStyle(.plain).menuIndicator(.hidden)
         .tint(ink).accessibilityLabel("Visuals").accessibilityValue(state.visual.rawValue)
      Button {
         state.panel = .settings
      } label: {
         Label("Settings", systemImage: "gearshape").modifier(Pill(palette: palette))
      }.accessibilityFocused($focused, equals: .settings)
   }

}

extension Console {
   private var playSymbol: String { state.playing ? "pause.fill" : "play.fill" }

   private var play: some View {
      Button {
         state.toggle()
      } label: {
         Label(state.transport, systemImage: playSymbol).font(.body.weight(.semibold))
            .padding(.horizontal, 15).padding(.vertical, 6)
            .frame(minWidth: compact ? 88 : 110, maxWidth: compact ? 100 : 134, minHeight: 44)
            .foregroundStyle(dark ? Color(rgb: 0x161416) : .white)
            .background(Color(rgb: dark ? 0xF5BB79 : 0x924208), in: Capsule())
            .contentShape(Capsule())
      }.keyboardShortcut(.space, modifiers: [])
   }

   private var mute: some View {
      Button {
         state.mute()
      } label: {
         Image(systemName: state.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2")
            .font(.title3).frame(width: 30, height: 38).contentShape(Rectangle())
      }.accessibilityLabel(state.volume == 0 ? "Unmute" : "Mute")
   }

   private var volume: some View {
      HStack(spacing: 6) {
         mute
         Slider(value: $state.volume, in: 0...1) { Text("Volume") }.labelsHidden()
            .accessibilityValue(state.volume.formatted(.percent.precision(.fractionLength(0))))
         Text(state.volume.formatted(.percent.precision(.fractionLength(0)))).monospacedDigit().font(.subheadline)
            .foregroundStyle(state.fullScreen && !compact ? Color.white : secondary).fixedSize().frame(minWidth: 40, alignment: .trailing)
      }
   }

   private var transport: some View {
      HStack(spacing: 12) {
         play; volume
      }
   }
}
