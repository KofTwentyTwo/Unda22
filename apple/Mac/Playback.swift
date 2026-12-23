// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import AVFoundation
import UndaApple
import UndaEclipse

struct PlaybackState: Sendable {
   var playing = false
   var music = Listening()
   var frame: UInt64 = 0
   var lateCallbacks = 0
   var motion = Motion()
   var cue: UInt64 = 0
   var output: OutputDetails?
   var samples: [Float] = []
   var outputError: String?
   var requestFailed = false
   var request: String?

   var warning: String? {
      if let outputError { return outputError }
      return requestFailed ? "That change wasn’t available. Try again on the next bar." : nil
   }

   var notice: String {
      if music.selected != music.mode && music.holdingNext {
         return "\(music.selected.title) after Release or Move on"
      }
      var changes: [String] = []
      if music.moving {
         changes.append("Move")
      }
      else if music.pending == .hold && !music.held {
         changes.append("Hold")
      }
      else if music.pending == .release && music.held {
         changes.append("Release")
      }
      if music.selected != music.mode { changes.append(music.selected.title) }
      guard !changes.isEmpty else { return "" }
      return changes.joined(separator: " + ") + (playing ? " on the next bar" : " queued · Press Play to hear it")
   }

   /// Consume a packet only after the device has played it, including after pause and resume.
   mutating func confirm(frame: UInt64, rate: UInt32, cue: UInt64) {
      self.frame = frame
      self.cue = cue
      music.advance(frame: frame, rate: UInt64(rate))
   }
}

private struct Packet {
   let buffer: AVAudioPCMBuffer
   let end: UInt64
   let event: UInt32
   let cue: UInt64
   let samples: [Float]
}

// All mutable audio state belongs to queue. Core Audio performs device-rate
// conversion in the mixer. Its callbacks only enqueue work on the producer.
final class Playback: @unchecked Sendable {
   private let queue = DispatchQueue(label: "Unda22.audio", qos: .userInitiated)
   private let rate: UInt32
   private let seed: UInt64
   private let publish: @MainActor @Sendable (PlaybackState) -> Void
   private var session: OpaquePointer?
   private var engine = AVAudioEngine()
   private var node = AVAudioPlayerNode()
   private var configuration: NSObjectProtocol?
   private var state = PlaybackState()
   private var packets: [Packet] = []
   private var clock = OutputClock()
   private var rendered: UInt64 = 0
   private var gain = Float(ListeningVolume.initial)
   private static let packetsPerSecond: UInt32 = 40
   private static let bufferDepth = 10
   private static let stereo = 2

   init(rate: UInt32, seed: UInt64 = .random(in: .min ... .max), publish: @escaping @MainActor @Sendable (PlaybackState) -> Void) {
      self.rate = rate
      self.seed = seed
      self.publish = publish
   }

   deinit {
      if let configuration { NotificationCenter.default.removeObserver(configuration) }
      engine.stop()
      ua_destroy(session)
   }

   func play(remote: Bool = false) {
      queue.async {
         guard !remote || self.state.outputError == nil else { return }
         self.start()
      }
   }
   func pause() { queue.async { self.stop(self.state.outputError) } }
   func routeChanged() { queue.async { self.stop("Output changed. Check volume, then press Play.") } }

   func volume(_ value: Float) {
      queue.async {
         self.gain = min(1, max(0, value))
         self.node.volume = self.gain
      }
   }

   func direct(_ choice: Choice) {
      queue.async { self.submit(choice) }
   }

   func toggleHold() {
      queue.async { self.submit(self.state.music.holdAction) }
   }

   /// Prepare the same session for paused requests and playback. Opening the audio device can wait.
   private func prepare() -> Bool {
      if session == nil { session = ua_create(seed, rate) }
      return session != nil
   }

   private func submit(_ choice: Choice) {
      guard !state.music.moving || Choice.modes.contains(choice) else { return }
      var boundary: UInt64 = 0
      guard prepare(), ua_direct(session, choice.rawValue, &boundary) == 0, boundary > 0 else {
         state.requestFailed = true
         send()
         return
      }
      state.requestFailed = false
      state.music.request(choice, boundary: boundary)
      state.request = "\(choice.title) · source frame \(boundary)"
      send()
      state.request = nil
   }

   private func send() {
      DispatchQueue.main.async { [publish, state] in publish(state) }
   }

   private func stop(_ reason: String?) {
      clock.invalidate()
      if let configuration { NotificationCenter.default.removeObserver(configuration) }
      configuration = nil
      node.stop()
      engine.stop()
      state.playing = false
      // Keep unconfirmed packets. A partially played packet may repeat on resume.
      if reason != nil { state.output = nil }
      state.outputError = reason
      send()
   }

   private func start() {
      guard !state.playing else { return }
      guard prepare(),
         let format = AVAudioFormat(standardFormatWithSampleRate: Double(rate), channels: AVAudioChannelCount(Self.stereo))
      else { stop("Could not start the composer"); return }
      engine = AVAudioEngine()
      node = AVAudioPlayerNode()
      engine.attach(node)
      guard engine.outputNode.outputFormat(forBus: 0).channelCount > 0 else {
         stop("Select an audio output, then press Play")
         return
      }
      engine.connect(node, to: engine.mainMixerNode, format: format)
      node.volume = gain
      let token = clock.generation
      configuration = NotificationCenter.default.addObserver(
         forName: .AVAudioEngineConfigurationChange, object: engine, queue: nil
      ) { [weak self] _ in
         self?.queue.async { [weak self] in
            guard let self, self.clock.generation == token else { return }
            self.stop("Audio configuration changed. Press Play to resume.")
         }
      }
      guard (try? engine.start()) != nil else {
         stop("Output unavailable. Check the device and retry.")
         return
      }
      for packet in packets { schedule(packet) }
      guard fill() else { return }
      let destination = engine.outputNode.outputFormat(forBus: 0)
      guard let output = OutputDetails(rate: destination.sampleRate, channels: Int(destination.channelCount)) else {
         stop("Output unavailable. Check the device and retry.")
         return
      }
      state.output = output
      node.play()
      state.playing = true
      state.outputError = nil
      send()
   }

   private func fill() -> Bool {
      let count = rate / Self.packetsPerSecond
      let format = node.outputFormat(forBus: 0)
      while packets.count < Self.bufferDepth {
         guard let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: count),
            let channels = buffer.floatChannelData
         else {
            stop("Could not allocate an audio buffer")
            return false
         }
         var samples = [Float](repeating: 0, count: Int(count) * Self.stereo)
         let capacity = samples.count
         guard ua_render(session, &samples, capacity, count) == 0 else {
            stop("Composer stopped")
            return false
         }
         buffer.frameLength = count
         for index in 0..<Int(count) {
            channels[0][index] = samples[Self.stereo * index]
            channels[1][index] = samples[Self.stereo * index + 1]
         }
         rendered += UInt64(count)
         let packet = Packet(buffer: buffer, end: rendered, event: ua_event(session), cue: ua_cue(session), samples: samples)
         packets.append(packet)
         schedule(packet)
      }
      return true
   }

   private func schedule(_ packet: Packet) {
      let token = clock.generation
      let end = packet.end
      node.scheduleBuffer(packet.buffer, completionCallbackType: .dataPlayedBack) { [weak self] _ in
         self?.queue.async { [weak self] in self?.completed(token, end) }
      }
   }

   private func completed(_ token: UInt64, _ end: UInt64) {
      guard let first = packets.first, first.end == end,
         clock.accept(token: token, end: end, now: DispatchTime.now().uptimeNanoseconds)
      else { return }
      packets.removeFirst()
      state.confirm(frame: end, rate: rate, cue: first.cue)
      state.samples = first.samples
      state.motion.advance(frame: end, rate: rate, event: first.event)
      state.lateCallbacks = clock.lateCallbacks
      if fill() { send() }
   }
}
