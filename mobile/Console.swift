// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import MetalKit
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

struct Display: UIViewRepresentable {
   let create: () -> MTKView
   let visual: Visual
   var instant: Date? = nil

   func makeUIView(context: Context) -> MTKView { create() }

   func updateUIView(_ view: MTKView, context: Context) {
      view.setNeedsDisplay()
   }

   static func dismantleUIView(_ view: MTKView, coordinator: ()) {
      view.delegate = nil
   }
}

private struct Pill: ViewModifier {
   let palette: PlayerPalette
   @Environment(\.colorSchemeContrast) private var contrast

   func body(content: Content) -> some View {
      content.font(.subheadline.weight(.medium)).multilineTextAlignment(.center)
         .padding(.horizontal, 8).padding(.vertical, 6).frame(maxWidth: .infinity, minHeight: 46)
         .foregroundStyle(Color(rgb: palette.ink))
         .background(Color(rgb: palette.button), in: Capsule())
         .overlay(Capsule().strokeBorder(Color(rgb: palette.ink).opacity(contrast == .increased ? 0.65 : 0.17)))
         .contentShape(Capsule())
   }
}

struct Console: View {
   @Bindable var state: PlayerState
   @Environment(\.colorScheme) private var scheme
   @Environment(\.colorSchemeContrast) private var contrast
   @Environment(\.dynamicTypeSize) private var typeSize
   @AppStorage("theme") private var theme = "System"
   @AppStorage("dj") private var dj = true
   @State private var showingSplash = UserDefaults.standard.object(forKey: "splash") as? Bool ?? true
   @State private var panel: Panel?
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
   private var large: Bool { typeSize.isAccessibilitySize }
   private var split: Bool { state.split && present && !large }

   var body: some View {
      ZStack {
         surface.ignoresSafeArea()
         if state.expanded {
            fullscreen
         }
         else {
            GeometryReader { space in
               let short = split && space.size.height < 460
               ScrollView {
                  VStack(alignment: .leading, spacing: short ? 4 : 12) {
                     if !short { header }
                     if split {
                        HStack(spacing: 24) {
                           VStack(spacing: 4) {
                              if short { header }
                              stage.frame(height: state.stage.height)
                           }.frame(width: state.stage.width)
                           controls(short: short)
                        }
                     }
                     else {
                        if present {
                           stage.frame(height: state.stage.height)
                        }
                        controls(short: false)
                     }
                  }
                  .frame(maxWidth: split ? .infinity : present ? state.stage.width : 600)
                  .padding(.horizontal, 20).padding(.vertical, short ? 6 : 12)
                  .frame(maxWidth: .infinity, minHeight: space.size.height, alignment: .center)
               }
               .scrollBounceBehavior(.basedOnSize)
            }
            .accessibilityHidden(showingSplash)
            if showingSplash { Intro(state: state, visible: $showingSplash) }
         }
      }
      .foregroundStyle(ink).tint(accent)
      .buttonStyle(.plain)
      .environment(\.colorScheme, dark ? .dark : .light)
      .sheet(item: $panel, onDismiss: { focused = .settings }) { destination in
         Panels(state: state, initial: destination)
            .tint(accent)
            .preferredColorScheme(preference)
      }
      .preferredColorScheme(preference)
      .onChange(of: state.expanded) { _, value in
         focused = value ? .collapse : (present ? .expand : .settings)
      }
   }

   private var preference: ColorScheme? { theme == "Dark" ? .dark : theme == "Light" ? .light : nil }

   private var header: some View {
      HStack(spacing: 10) {
         Horizon().frame(width: 27, height: 27).foregroundStyle(mark)
         Text("Unda22").font(.subheadline.weight(.semibold)).tracking(0.45)
         Spacer(minLength: 0)
         if present && state.graphics {
            Button { state.expanded = true } label: {
               HStack(spacing: 8) {
                  if !large { Text(state.visual.rawValue).font(.footnote.weight(.medium)) }
                  Image(systemName: "arrow.up.left.and.arrow.down.right")
               }.frame(minWidth: 44, minHeight: 44, alignment: .trailing).contentShape(Rectangle())
            }
            .foregroundStyle(secondary).accessibilityLabel("Full screen").accessibilityValue(state.visual.rawValue)
            .accessibilityFocused($focused, equals: .expand)
         }
      }
   }

   @ViewBuilder private var instrument: some View {
      if state.graphics, let makeView = state.makeView {
         Display(create: { makeView(false) }, visual: state.visual)
            .accessibilityElement(children: .ignore)
            .accessibilityLabel(state.visual == .sky ? "Blue Hour eclipse over the lake" : state.visual.rawValue)
            .accessibilityValue(state.reading)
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
      }
   }

   private var fullscreen: some View {
      VStack(spacing: 0) {
         HStack {
            Menu {
               scenePicker
            } label: {
               Label(state.visual.rawValue, systemImage: "chevron.down").font(.headline).frame(minHeight: 44)
            }.accessibilityLabel("Visuals").accessibilityValue(state.visual.rawValue)
            Spacer()
            Button { state.expanded = false } label: {
               Label("Exit full screen", systemImage: "arrow.down.right.and.arrow.up.left")
                  .labelStyle(.iconOnly).frame(minWidth: 44, minHeight: 44)
            }
            .keyboardShortcut(.cancelAction).accessibilityFocused($focused, equals: .collapse)
         }.padding(.horizontal, 20)
         instrument.frame(maxWidth: .infinity, maxHeight: .infinity)
         if !state.notice.isEmpty {
            Text(state.notice).font(.callout).multilineTextAlignment(.center)
               .padding(.horizontal, 20).accessibilityAddTraits(.updatesFrequently)
         }
         HStack {
            Button { state.toggle?() } label: {
               Label(state.transport, systemImage: playSymbol).frame(minHeight: 48)
            }.keyboardShortcut("p")
            Spacer()
            Text(state.clock).monospacedDigit()
            Spacer()
            mute
         }.padding(.horizontal, 20)
      }.foregroundStyle(.white).background(Color.black.ignoresSafeArea())
         .accessibilityAction(.escape) { state.expanded = false }
   }

   private func controls(short: Bool) -> some View {
      VStack(alignment: .leading, spacing: short ? 5 : 12) {
         VStack(alignment: .leading, spacing: short ? 2 : 5) {
            if short {
               HStack { title(short); Spacer(minLength: 6); focusMenu }
            }
            else {
               focusMenu
               title(false)
            }
            if !short { Text("120 BPM   ·   F♯ minor   ·   4/4").foregroundStyle(secondary) }
            Text("\(state.status)  ·  \(state.clock)").monospacedDigit().foregroundStyle(secondary)
            if !state.notice.isEmpty {
               Text(state.notice).font(.subheadline.weight(.medium)).foregroundStyle(accent)
                  .fixedSize(horizontal: false, vertical: true)
            }
         }
         if dj && !short { notes }
         actions
         Divider()
         transport
         Label(state.format, systemImage: "headphones").font(.footnote).foregroundStyle(secondary)
            .fixedSize(horizontal: false, vertical: true)
      }.frame(maxWidth: .infinity, alignment: .leading)
   }

   private func title(_ small: Bool) -> some View {
      Text("Blue Hour").font(small ? .title2.weight(.semibold) : .largeTitle.weight(.semibold))
         .tracking(-0.8).accessibilityAddTraits(.isHeader)
   }

   private var focusMenu: some View {
      Menu {
         Picker("Listening mode", selection: Binding(get: { state.music.selected }, set: { state.choose($0) })) {
            ForEach(Choice.modes, id: \.self) { Text($0.title).tag($0) }
         }
      } label: {
         HStack(spacing: 6) {
            Text(state.music.mode.title.uppercased()).tracking(2.2)
            Image(systemName: "chevron.down").imageScale(.small)
         }.font(.caption.weight(.bold)).foregroundStyle(accent)
            .frame(minWidth: 68, minHeight: 44, alignment: .leading).contentShape(Rectangle())
      }.accessibilityLabel("Listening mode").accessibilityValue(state.music.mode.title)
   }

   private var notes: some View {
      Button { panel = .guide } label: {
         Grid(alignment: .leading, horizontalSpacing: 14, verticalSpacing: 5) {
            note("NOW", state.guide.now)
            note("NEXT", state.guide.next)
         }.fixedSize(horizontal: false, vertical: true).frame(minHeight: 48).contentShape(Rectangle())
      }.accessibilityHint("Opens the listening guide").accessibilityFocused($focused, equals: .guide)
   }

   @ViewBuilder private func note(_ key: String, _ value: String) -> some View {
      let label = Text(key).font(.caption.weight(.bold)).tracking(1.3).foregroundStyle(accent)
      let message = Text(value).font(.callout).foregroundStyle(secondary)
      if large { label; message }
      else { GridRow(alignment: .firstTextBaseline) { label; message } }
   }

   private var actions: some View {
      ViewThatFits(in: .horizontal) {
         if !large {
            HStack(spacing: 9) { directions; utilities }.frame(minWidth: 530)
         }
         if state.row && !large && typeSize <= .xxLarge {
            VStack(spacing: 8) {
               HStack(spacing: 10) { directions }
               HStack(spacing: 10) { utilities }
            }
         }
         VStack(spacing: 8) { directions; utilities }
      }
   }

   @ViewBuilder private var directions: some View {
      Button { state.choose(state.music.holdAction) } label: {
         Text(state.music.holdLabel).modifier(Pill(palette: palette))
      }.keyboardShortcut("h", modifiers: [.command, .shift]).disabled(state.music.moving)
         .opacity(state.music.moving ? 0.48 : 1)
         .accessibilityHint("Changes the groove on the next available bar")
      Button { state.choose(.move) } label: {
         Text(state.music.moving ? "Move queued" : "Move on").modifier(Pill(palette: palette))
      }.keyboardShortcut(.rightArrow, modifiers: .command).disabled(state.music.moving)
         .accessibilityHint("Requests a new bass line and a high reply for eight bars")
   }

   @ViewBuilder private var utilities: some View {
      Menu {
         scenePicker
         if present && state.graphics {
            Button("Full screen", systemImage: "arrow.up.left.and.arrow.down.right") { state.expanded = true }
         }
      } label: {
         Label("Visuals", systemImage: "waveform").modifier(Pill(palette: palette))
      }.accessibilityLabel("Visuals").accessibilityValue(state.visual.rawValue)
      Button { panel = .settings } label: {
         Label("Settings", systemImage: "gearshape").modifier(Pill(palette: palette))
      }.accessibilityFocused($focused, equals: .settings).keyboardShortcut(",")
   }

   private var playSymbol: String { state.resume ? "xmark" : state.playing ? "pause.fill" : "play.fill" }

   private var play: some View {
      Button { state.toggle?() } label: {
         Label(state.transport, systemImage: playSymbol).font(.body.weight(.semibold))
            .padding(.horizontal, 15).padding(.vertical, 6)
            .frame(minWidth: 105, maxWidth: large ? .infinity : 134, minHeight: 52)
            .foregroundStyle(dark ? Color(rgb: 0x161416) : .white)
            .background(Color(rgb: dark ? 0xF5BB79 : 0x924208), in: Capsule())
            .contentShape(Capsule())
      }.keyboardShortcut("p")
   }

   private var mute: some View {
      Button { state.mute() } label: {
         Image(systemName: state.volume == 0 ? "speaker.slash.fill" : "speaker.wave.2")
            .font(.title3).frame(width: 44, height: 48).contentShape(Rectangle())
      }.accessibilityLabel(state.volume == 0 ? "Unmute" : "Mute").keyboardShortcut("u")
   }

   private var volume: some View {
      HStack(spacing: 6) {
         mute
         Slider(value: $state.volume, in: 0...1) { Text("Volume") }
            .accessibilityValue(state.volume.formatted(.percent.precision(.fractionLength(0))))
         Text(state.volume.formatted(.percent.precision(.fractionLength(0)))).monospacedDigit().font(.subheadline)
            .foregroundStyle(secondary).fixedSize().frame(minWidth: 42, alignment: .trailing)
      }
   }

   @ViewBuilder private var transport: some View {
      ViewThatFits(in: .horizontal) {
         if !large && !state.resume {
            HStack(spacing: 10) { play; volume.frame(minWidth: 185) }
         }
         VStack(alignment: .leading, spacing: 4) { play; volume }
      }
   }
}
