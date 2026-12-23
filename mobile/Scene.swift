// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import AVFAudio
import MetalKit
import SwiftUI
import UndaApple
import UndaEclipse

struct Entry: Identifiable {
   let id = UUID()
   let clock: String
   let message: String
   let error: Bool
}

@MainActor @Observable
final class PlayerState {
   var stage = CGSize(width: 335, height: 190)
   var split = false
   var row = true
   var playing = false
   var interrupted = false
   var resume = false
   var warning = ""
   var clock = "0:00:00"
   var output: OutputDetails?
   var route = ""
   var rate = 96000
   var music = Listening()
   var guide = Listening().notes(0)
   var log: [Entry] = []
   var graphics = false
   var expanded = false
   var reading = ""
   var visual = Visual(rawValue: UserDefaults.standard.string(forKey: "visual") ?? "") ?? .sky {
      didSet {
         if visual == .off { expanded = false }
         UserDefaults.standard.set(visual.rawValue, forKey: "visual")
         reading = ""
         record("Visuals · \(visual.rawValue)")
         refresh?()
      }
   }

   var volume = min(1.0, max(0.0, UserDefaults.standard.object(forKey: "volume") as? Double ?? ListeningVolume.initial)) {
      didSet {
         if volume == 0 && oldValue > 0 {
            UserDefaults.standard.set(oldValue, forKey: "restore")
         }
         UserDefaults.standard.set(volume, forKey: "volume")
         gain?(volume)
      }
   }

   var makeView: ((Bool) -> MTKView)?
   var toggle: (() -> Void)?
   var gain: ((Double) -> Void)?
   var request: ((UInt32) -> UInt64)?
   var refresh: (() -> Void)?
   @ObservationIgnored var cue: UInt64 = 0
   @ObservationIgnored var gaps: UInt32 = 0

   var status: String {
      if interrupted { return resume ? "Interrupted" : "Resume canceled" }
      return playing ? "Playing" : "Paused"
   }

   var transport: String {
      if interrupted && resume { return "Cancel resume" }
      return playing ? "Pause" : "Play"
   }

   var format: String {
      let destination = output?.label ?? "on Play"
      return "Source \(rate / 1000) kHz float   ·   Output \(destination)"
   }

   var notice: String {
      if !warning.isEmpty { return warning }
      if interrupted { return resume ? "Audio interrupted. Resume is pending." : "Play is available after the interruption." }
      if music.selected != music.mode && music.holdingNext { return "\(music.selected.title) after Release or Move on" }
      var changes: [String] = []
      if music.moving { changes.append("Move") }
      else if music.pending == .hold && !music.held { changes.append("Hold") }
      else if music.pending == .release && music.held { changes.append("Release") }
      if music.selected != music.mode { changes.append(music.selected.title) }
      if !changes.isEmpty {
         return changes.joined(separator: " + ") + (playing ? " on the next bar" : " queued · Press Play to hear it")
      }
      return ""
   }

   func mute() {
      let last = UserDefaults.standard.double(forKey: "restore")
      volume = volume > 0 ? 0 : ListeningVolume.restored(last)
   }

   func record(_ message: String, error: Bool = false) {
      log.append(Entry(clock: clock, message: message, error: error))
      if log.count > 250 { log.removeFirst(log.count - 250) }
   }

   func choose(_ choice: Choice) {
      guard !music.moving || Choice.modes.contains(choice) else { return }
      guard let frame = request?(choice.rawValue), frame > 0 else {
         warning = "That change wasn’t available. Try again on the next bar."
         record(warning, error: true)
         return
      }
      music.request(choice, boundary: frame)
      guide = music.notes(cue)
      record("\(choice.title) · source frame \(frame)")
      if UIAccessibility.isVoiceOverRunning {
         UIAccessibility.post(notification: .announcement, argument: notice.isEmpty ? guide.next : notice)
      }
   }
}

/// Bridges the render owner to one SwiftUI hierarchy. Meter ticks never publish
/// sample buffers or replace a settings sheet.
@objc(UndaScene) @MainActor
public final class UndaScene: NSObject {
   private let state = PlayerState()
   private lazy var meters = Instruments(rate: state.rate)
   private var motion = Motion()
   private var lastSecond: UInt64?
   private var lastVisual = Visual.off

   /// Load the exact same Metal source as the shared shader tests.
   @objc(libraryForDevice:)
   public func library(for device: MTLDevice) -> MTLLibrary? {
      try? device.makeLibrary(source: Eclipse.source(), options: nil)
   }

   /// Create the player once. The main controller continues to own audio.
   @objc(install:rate:graphics:makeView:toggle:gain:request:refresh:)
   public func install(_ parent: UIViewController, rate: Int, graphics: Bool, makeView: @escaping (Bool) -> MTKView,
                       toggle: @escaping () -> Void, gain: @escaping (Double) -> Void,
                       request: @escaping (UInt32) -> UInt64, refresh: @escaping () -> Void) {
      state.rate = rate
      state.graphics = graphics
      state.toggle = toggle
      state.gain = gain
      state.makeView = makeView
      state.request = request
      state.refresh = refresh
      gain(state.volume)
      state.record("\(buildLabel) · Engine ABI \(ua_engine_abi())")
      state.record("Blue Hour · \(rate / 1000) kHz · stereo float")
      state.record("Visuals · \(state.visual.rawValue) · \(graphics ? "Metal" : "Off")")
      if !graphics { state.record("Metal unavailable. Playback is still available.", error: true) }
      let host = UIHostingController(rootView: Console(state: state))
      parent.addChild(host)
      host.view.frame = parent.view.bounds
      host.view.autoresizingMask = [.flexibleWidth, .flexibleHeight]
      parent.view.addSubview(host.view)
      host.didMove(toParent: parent)
   }

   /// Consume the geometry tested in Layout.hpp.
   @objc(size:split:row:)
   public func size(_ stage: CGSize, split: Bool, row: Bool) {
      if state.stage != stage { state.stage = stage }
      if state.split != split { state.split = split }
      if state.row != row { state.row = row }
   }

   /// Keep audio and output failures separate from musical requests.
   @objc(status:playing:interrupted:resume:)
   public func status(_ message: String, playing: Bool, interrupted: Bool, resume: Bool) {
      lastSecond = nil
      state.playing = playing
      state.interrupted = interrupted
      state.resume = resume
      let issue = !["Paused", "Playing", "Interrupted"].contains(message)
      state.warning = issue ? message : ""
      state.record(issue ? message : state.status, error: issue)
      if UIAccessibility.isVoiceOverRunning {
         UIAccessibility.post(notification: .announcement, argument: issue ? message : state.status)
      }
   }

   /// The render callback only mirrors samples for a visible instrument.
   @objc public var metering: Bool { state.visual == .vu || state.visual == .spectrum }

   /// Only a clock tick, downbeat, output change or new phrase can update the controls.
   @objc(tick:cue:underruns:audio:)
   public func tick(_ frame: UInt64, cue: UInt64, underruns: UInt32, audio: Data?) {
      let second = frame / UInt64(state.rate)
      let changed = lastSecond != second
      if changed {
         lastSecond = second
         state.clock = String(format: "%llu:%02llu:%02llu", second / 3600, second / 60 % 60, second % 60)
      }
      var music = state.music
      music.advance(frame: frame, rate: UInt64(state.rate))
      if state.cue != cue || music != state.music {
         if state.music.mode != music.mode { state.record("Listening mode · \(music.mode.title)") }
         state.music = music
         state.cue = cue
         let guide = music.notes(cue)
         if guide != state.guide {
            state.guide = guide
            state.record("\(guide.now) · Next · \(guide.next)")
         }
      }
      if changed {
         let session = AVAudioSession.sharedInstance()
         let output = OutputDetails(rate: session.sampleRate, channels: session.outputNumberOfChannels)
         let ports = session.currentRoute.outputs.map { $0.portType.rawValue }.joined(separator: ", ")
         let route = output.map { details in
            let frames = Int(exactly: (session.ioBufferDuration * Double(details.rate)).rounded())
            let buffer = frames.flatMap { $0 > 0 ? "\($0) frames per I/O buffer" : nil }
            return [ports, details.channelLabel, buffer].compactMap { $0 }.filter { !$0.isEmpty }.joined(separator: " · ")
         } ?? ""
         if state.output != output || state.route != route {
            state.output = output
            state.route = route
            if output != nil { state.record("\(state.format) · \(route)") }
         }
      }
      if state.gaps != underruns {
         state.gaps = underruns
         state.record("Short audio reads this session · \(underruns)", error: true)
      }
      if state.visual != lastVisual {
         meters.reset()
         lastVisual = state.visual
      }
      if let audio {
         let samples = audio.withUnsafeBytes { Array($0.bindMemory(to: Float.self)) }
         meters.update(samples, frame: frame, visual: state.visual, reduced: UIAccessibility.isReduceMotionEnabled)
         if changed || state.reading.isEmpty { state.reading = meters.reading }
      }
   }

   /// Recompute pixel coordinates even when the transport is paused.
   @objc(bind:brand:frame:event:width:height:reduced:)
   public func bind(_ encoder: MTLRenderCommandEncoder, brand: Bool, frame: UInt64, event: UInt32, width: Float, height: Float, reduced: Bool) {
      var values: [Float]
      if !brand && metering {
         values = [width, height, state.visual == .vu ? 2 : 1] + meters.values
      }
      else {
         motion.advance(frame: frame, rate: UInt32(state.rate), event: event)
         values = motion.uniforms(width: width, height: height, reduced: reduced)
         if brand && !state.playing && !reduced {
            values[2] = Float(CACurrentMediaTime().truncatingRemainder(dividingBy: 3600))
         }
      }
      values.withUnsafeBytes { bytes in
         if let base = bytes.baseAddress { encoder.setFragmentBytes(base, length: bytes.count, index: 0) }
      }
   }
}
