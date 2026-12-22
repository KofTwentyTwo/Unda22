// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT
import SwiftUI
import Accelerate

public enum Visual: String, CaseIterable {
   case sky = "Blue Hour", spectrum = "Hi-Fi Spectrum", vu = "Stereo VU", off = "Off"
}

public func passage(_ word: UInt32) -> String {
   guard word != 0 else { return "Listen for the opening pulse" }
   let names = ["", "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"]
   func pitch(_ shift: Int) -> String {
      let i = Int((word >> shift) & 15)
      return i < names.count ? names[i] : ""
   }
   let melody = [8,12,16].map(pitch).filter { !$0.isEmpty }.joined(separator: " · ")
   let voice = word & (1 << 22) == 0 ? "Pluck" : "Lead"
   let bass = pitch(0) == pitch(4) ? pitch(0) : pitch(0) + " → " + pitch(4)
   return (melody.isEmpty ? "Pulse and chords" : voice + "   " + melody) + "   /   Bass " + bass
}

// Stereo FFT with the Windows player's 85.33 ms Hann window and band edges.
public final class Meter {
   let length: Int
   let fft: vDSP.DiscreteFourierTransform<Float>?
   let window: [Float]
   public init(rate: Int) {
      length = rate == 96000 ? 8192 : 4096
      fft = try? vDSP.DiscreteFourierTransform(count: length, direction: .forward, transformType: .complexComplex, ofType: Float.self)
      window = (0..<length).map { 0.5 - 0.5 * cos(2 * Float.pi * Float($0) / Float(rate == 96000 ? 8192 : 4096)) }
   }
   public func read(_ samples: [Float], vu: Bool) -> [Float] {
      guard samples.count == length * 2 else { return [] }
      var l = [Float](repeating: 0, count: length), r = l
      for i in 0..<length {
         l[i] = samples[i*2]
         r[i] = samples[i*2+1]
      }
      if vu {
         return [l,r].map { channel in
            let avg = channel.reduce(Float.zero) { $0 + abs($1) } / Float(length)
            return min(1, max(0, (20 * log10(max(0.000001, avg * .pi / 0.4)) + 30) / 36))
         }
      }
      guard let bins = fft?.transform(real: vDSP.multiply(l,window), imaginary: vDSP.multiply(r,window)) else { return [] }
      let edges = [2,4,5,6,8,10,13,17,22,29,37,48,63,82,107,139,181,236,307,400,521,679,885,1153,1502]
      func power(_ k: Int) -> Float {
         bins.real[k]*bins.real[k] + bins.imaginary[k]*bins.imaginary[k]
      }
      return (0..<24).map { band in
         var sum: Float = 0
         for k in edges[band]..<edges[band+1] { sum += power(k) + power(length-k) }
         let db = 10 * log10(max(1e-12, sum / (0.375 * Float(length * length))))
         return min(1, max(0, (db + 74) / 68))
      }
   }
}

@MainActor public final class Deck: ObservableObject {
   @Published public var visual = Visual(rawValue: UserDefaults.standard.string(forKey: "visual") ?? "") ?? .sky {
      didSet { UserDefaults.standard.set(visual.rawValue, forKey: "visual"); levels = []; changed?(visual) }
   }
   @Published public var levels: [Float] = []
   @Published var notes = ""
   var detail = ""
   @Published var clock = ""
   @Published var entries: [String] = []
   public var changed: ((Visual) -> Void)?
   public var themeChanged: ((String) -> Void)?
   public var expand: (() -> Void)?
   public var gainChanged: ((Double) -> Void)?
   public var gain = UserDefaults.standard.object(forKey:"volume") as? Double ?? 0.4
   public var rate = 48000
   public var output = 0
   private var previous = ""
   public init() {}
   public func update(frame: UInt64, cue: UInt64, held: Bool, message: String) {
      let t = Int(frame) / rate
      let stamp = String(format:"%02d:%02d:%02d",t/3600,t/60%60,t%60)
      if stamp != clock { clock = stamp }
      let now = passage(UInt32(truncatingIfNeeded: cue))
      let next = cue >> 32 == 0 ? (held ? "Varying this groove" : "Listen for the next phrase") : passage(UInt32(cue >> 32))
      let a = UInt32(truncatingIfNeeded:cue), b = UInt32(cue >> 32)
      if b == 0 {
         detail = held ? "The chord echoes before the groove repeats. Release lets the set move on." : "Play to hear the opening pluck over a moving bass."
      } else if b & 0xf00 == 0 {
         detail = "The tune drops out for four bars. Follow the bass and the pulse."
      } else if (a ^ b) & 0xfff00 == 0 {
         detail = (a ^ b) & (1<<22) == 0 ? "Listen for the same notes against the next bass line." : "The other voice picks up these same notes in the next four bars."
      } else if (a ^ b) & (1<<22) != 0 {
         detail = b & (1<<22) == 0 ? "The pluck takes over from the lead." : "Listen for the lead taking over from the pluck."
      } else if (a ^ b) & (3<<27) != 0 {
         detail = ((b >> 27) & 3) > ((a >> 27) & 3) ? "Listen for extra ticks between beats." : "The drums thin out in the next passage."
      } else if b & (1<<24) != 0 {
         detail = "The next figure leaves a bar for the chords to ring."
      } else {
         detail = "Listen for the change from " + now + " to " + next + "."
      }
      let lines = (held ? "Holding   " : "Now   ") + now + "\nNext   " + next
      if previous != message || lines != notes {
         previous = message
         notes = lines
         entries.append(stamp + "   " + message + "\n" + lines)
         if entries.count > 250 { entries.removeFirst() }
      }
   }
}

public struct Meters: View {
   @ObservedObject var deck: Deck
   @Environment(\.accessibilityReduceMotion) var reduced
   public init(_ deck: Deck) { self.deck = deck }
   public var body: some View {
      VStack(spacing: 12) {
         Text(deck.visual.rawValue.uppercased()).font(.caption.bold()).tracking(2)
         if deck.visual == .vu {
            ForEach(0..<2,id: \.self) { i in
               HStack {
                  Text(i == 0 ? "L" : "R")
                  GeometryReader { geo in
                     let value = deck.levels.count == 2 ? CGFloat(deck.levels[i]) : 0
                     ZStack(alignment: .leading) {
                        Rectangle().fill(.white.opacity(0.09))
                        Rectangle().fill(LinearGradient(colors:[.mint,.yellow,.red],startPoint:.leading,endPoint:.trailing))
                           .mask(alignment:.leading) { Rectangle().frame(width:geo.size.width*value) }
                        Rectangle().fill(.white).frame(width:2).offset(x:geo.size.width*30/36)
                     }
                  }.frame(height:22)
               }
            }
            Text("−30                         0 VU     +6").font(.caption.monospaced())
         } else {
            HStack(alignment:.bottom, spacing:3) {
               ForEach(0..<24,id: \.self) { i in
                  GeometryReader { geo in
                     let value = deck.levels.count == 24 ? CGFloat(deck.levels[i]) : 0
                     Capsule().fill(LinearGradient(colors:[.orange,.mint,.cyan],startPoint:.top,endPoint:.bottom))
                        .mask(alignment:.bottom) { Rectangle().frame(height:max(2,geo.size.height*value)) }
                  }
               }
            }
            HStack { Text("24 Hz"); Spacer(); Text("1 kHz"); Spacer(); Text("17.6 kHz") }.font(.caption.monospaced())
         }
      }.padding().foregroundStyle(.white).background(Color(red:0.025,green:0.055,blue:0.11))
         .clipShape(RoundedRectangle(cornerRadius:18)).animation(reduced ? nil : .linear(duration:0.08),value:deck.levels)
   }
}

public struct DeckPanel: View {
   @ObservedObject var deck: Deck
   @AppStorage("theme") private var theme = "System"
   @AppStorage("splash") private var splash = true
   @AppStorage("dj") private var dj = true
   @AppStorage("quality") private var quality = 96000
   @AppStorage("volume") private var volume = 0.4
   @AppStorage("restore") private var restore = 0.2
   @State private var panel = ""
   @State private var frozen = ""
   @State private var errors = false
   @State private var follow = true
   @State private var history: [String] = []
   private let project = "https://git.kof22.com/KofTwentyTwo/Unda22"
   public init(_ deck: Deck) { self.deck = deck }
   func open(_ title: String) {
      frozen = dj ? deck.notes + "\n\n" + deck.detail : ""
      history = deck.entries
      panel = title
   }
   public var body: some View {
      VStack(alignment:.leading,spacing:10) {
         HStack {
            Menu {
               Picker("Theme",selection:$theme) {
                  ForEach(["System","Light","Dark"],id: \.self) { Text($0) }
               }
               Toggle("DJ notes",isOn:$dj)
               Button("Listening guide") { open("Listening guide") }
               Button("Activity log") { open("Activity log") }
               Picker("Audio quality on next launch",selection:$quality) {
                  Text("48 kHz · Hi-Fi").tag(48000)
                  Text("96 kHz").tag(96000)
               }
               Toggle("Show splash at startup",isOn:$splash)
               Divider()
               Button("About Unda22") { open("About Unda22") }
               Link("Website",destination:URL(string:"https://kof22.com/")!)
               Button("Support") { open("Listening guide") }
               Link("Issues",destination:URL(string:project+"/issues")!)
               Link("Report an issue",destination:URL(string:project+"/issues/new")!)
               #if os(iOS)
               Link("TestFlight updates",destination:URL(string:"itms-beta://")!)
               #else
               Link("Check releases",destination:URL(string:project+"/releases")!)
               #endif
            } label: { Label("Settings",systemImage:"gearshape") }
            Spacer()
            Menu {
               if deck.visual != .off, let expand = deck.expand {
                  Button("Full screen") { expand() }
               }
               Picker("Visuals",selection:$deck.visual) {
                  ForEach(Visual.allCases,id: \.self) { Text($0.rawValue).tag($0) }
               }
            } label: { Label(deck.visual.rawValue,systemImage:"waveform") }.accessibilityLabel("Visuals")
         }
         Text("\(deck.clock)   ·   120 BPM   ·   F♯ minor   ·   4/4").font(.caption.monospacedDigit())
         Text("Source \(deck.rate/1000) kHz" + (deck.output > 0 ? "   ·   Output \(deck.output) Hz" : "")).font(.caption).foregroundStyle(.secondary)
         HStack {
            Button(volume == 0 ? "Unmute" : "Mute") { volume = volume == 0 ? restore : 0 }
            Slider(value:$volume,in:0...1) { Text("Volume") }
         }.onChange(of:volume) { old,new in
            if old > 0 && new == 0 { restore = old }
            deck.gain = new
            deck.gainChanged?(new)
         }
         if dj {
            Button { open("Listening guide") } label: {
               Text(deck.notes).font(.callout).multilineTextAlignment(.leading).fixedSize(horizontal:false,vertical:true)
            }.buttonStyle(.plain).accessibilityHint("Open listening guide")
         }
      }.onChange(of:theme,initial:true) { _,value in deck.themeChanged?(value) }
      .sheet(isPresented:Binding(get:{!panel.isEmpty},set:{if !$0 { panel = "" }})) {
         VStack(alignment:.leading,spacing:16) {
            HStack { Text(panel).font(.title2.bold()); Spacer(); Button("Done") { panel = "" } }
            ScrollView {
               VStack(alignment:.leading,spacing:14) {
                  if panel == "Listening guide" {
                     Text(frozen).bold()
                     Text("Follow the pluck over the bass. Each line describes four bars. Listen for the lead to pick up the same notes in a higher register.")
                     Text("Flow lets the set unfold. Stay here echoes the chord and varies the groove until Release. Move on brings a new bass and a high reply for eight bars. Changes land on the next available bar.")
                     Text("The spectrum measures 24 bands before volume. Stereo VU follows the average level on each channel. The white mark is 0 VU.")
                     Text("Each bar takes two seconds at 120 BPM. F♯ minor is the home key. Pause keeps your place while mute lets the music continue.")
                     Text("Your system converts the source rate when it differs from the output rate.")
                  } else if panel == "Activity log" {
                     Toggle("Follow",isOn:$follow).onChange(of:follow) { _,_ in history = deck.entries }
                     Toggle("Errors only",isOn:$errors)
                     ForEach(Array((follow ? deck.entries : history).reversed().enumerated()),id:\.offset) { _,line in
                        if !errors || line.localizedStandardContains("failed") || line.localizedStandardContains("unavailable") || line.localizedStandardContains("check") {
                           Text(line).font(.caption.monospaced()).textSelection(.enabled)
                        }
                     }
                  } else {
                     let info = Bundle.main.infoDictionary ?? [:]
                     Text("Blue Hour · Offline progressive house")
                     Text("32-bit stereo synthesis · Core Audio · Metal")
                     Text("Source base cacc542 · Apple preview")
                     Text("© 2026 James Maes · KofTwentyTwo")
                     Text("Version \(info["CFBundleShortVersionString"] as? String ?? "Unpublished") (\(info["CFBundleVersion"] as? String ?? "local"))")
                     Link("James Maes",destination:URL(string:"https://kof22.com/about")!)
                     Link("KofTwentyTwo",destination:URL(string:"https://kof22.com/")!)
                     Link("Project",destination:URL(string:project)!)
                     Link("Credits and licenses · MIT",destination:URL(string:project+"/src/branch/main/LICENSE")!)
                     Link("Report a problem",destination:URL(string:project+"/issues/new")!)
                  }
               }.frame(maxWidth:.infinity,alignment:.leading)
            }
         }.padding(24).frame(minWidth:280,minHeight:320)
      }
   }
}

public struct LaunchPanel: View {
   @Binding var visible: Bool
   public init(_ visible: Binding<Bool>) { _visible = visible }
   public var body: some View {
      VStack(spacing:14) {
         Image(systemName:"moon.stars.fill").font(.largeTitle).foregroundStyle(.cyan)
         Text("Unda22").font(.largeTitle.bold())
         Text("BLUE HOUR").tracking(5)
         Text("Local synthesis · Core Audio · Metal").font(.caption)
         Button("Skip") { visible = false }.keyboardShortcut(.cancelAction)
      }.frame(maxWidth:.infinity,maxHeight:.infinity).foregroundStyle(.white)
         .background(Color(red:0.035,green:0.055,blue:0.11))
         .task { try? await Task.sleep(for:.seconds(1.6)); visible = false }
   }
}
