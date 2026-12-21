// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import AVFoundation
import CoreAudio
import UndaApple
import UndaEclipse

struct PlaybackState: Sendable {
   var playing = false
   var holding = false
   var pending: UInt32?
   var mode: UInt32 = 4
   var boundary: UInt64?
   var frame: UInt64 = 0
   var lateCallbacks = 0
   var motion = Motion()
   var cue: UInt64 = 0
   var outputRate = 0
   var samples: [Float] = []
   var message = "Ready"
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
   private let publish: @MainActor @Sendable (PlaybackState) -> Void
   private var session: OpaquePointer?
   private var engine = AVAudioEngine()
   private var node = AVAudioPlayerNode()
   private var configuration: NSObjectProtocol?
   private var state = PlaybackState()
   private var packets: [Packet] = []
   private var clock = OutputClock()
   private var rendered: UInt64 = 0
   private var gain: Float = 0.4

   init(rate: UInt32, publish: @escaping @MainActor @Sendable (PlaybackState) -> Void) {
      self.rate = rate
      self.publish = publish
   }

   deinit {
      if let configuration { NotificationCenter.default.removeObserver(configuration) }
      engine.stop()
      ua_destroy(session)
   }

   func play() { queue.async { self.start() } }
   func pause() { queue.async { self.stop("Paused") } }
   func routeChanged() { queue.async { self.stop("Output changed. Check volume, then press Play.") } }

   func volume(_ value: Float) {
      queue.async {
         self.gain = min(1, max(0, value))
         self.node.volume = self.gain
      }
   }

   func direct(_ action: UInt32) {
      queue.async {
         guard self.session != nil, ua_supports(action) != 0 else { return }
         if self.state.holding && action >= 4 {
            self.state.pending = action
            self.send("Mode queued until Release or Move on")
            return
         }
         guard self.apply(action) else { return }
         if action == 2 || action == 3, let pending = self.state.pending {
            guard self.apply(pending) else { return }
         }
         self.send("Direction queued")
      }
   }

   private func apply(_ action: UInt32) -> Bool {
      var frame: UInt64 = 0
      guard ua_direct(session, action, &frame) == 0 else {
         send("Direction unavailable")
         return false
      }
      if action < 4 { state.holding = action == 1 }
      else { state.mode = action; state.pending = nil }
      state.boundary = frame
      return true
   }

   private func send(_ message: String? = nil) {
      if let message { state.message = message }
      DispatchQueue.main.async { [publish, state] in publish(state) }
   }

   private func stop(_ reason: String) {
      clock.invalidate()
      if let configuration { NotificationCenter.default.removeObserver(configuration) }
      configuration = nil
      node.stop()
      engine.stop()
      state.playing = false
      // Keep unconfirmed packets. A partially played packet may repeat on resume.
      send(reason)
   }

   private func start() {
      guard !state.playing else { return }
      if session == nil { session = ua_create(22, rate) }
      guard session != nil,
            let format = AVAudioFormat(standardFormatWithSampleRate: Double(rate), channels: 2)
      else { send("Could not start the composer"); return }
      engine = AVAudioEngine()
      node = AVAudioPlayerNode()
      engine.attach(node)
      guard engine.outputNode.outputFormat(forBus: 0).channelCount > 0 else {
         send("Select an audio output, then press Play")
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
      do { try engine.start() }
      catch { stop("Output unavailable. Check the device and retry."); return }
      for packet in packets { schedule(packet) }
      guard fill() else { return }
      state.outputRate = Int(engine.outputNode.outputFormat(forBus: 0).sampleRate)
      node.play()
      state.playing = true
      send("Playing")
   }

   private func fill() -> Bool {
      let count = rate / 40
      let format = node.outputFormat(forBus: 0)
      while packets.count < 10 {
         guard let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: count),
               let channels = buffer.floatChannelData else {
            stop("Could not allocate an audio buffer")
            return false
         }
         var samples = [Float](repeating: 0, count: Int(count) * 2)
         let capacity = samples.count
         guard ua_render(session, &samples, capacity, count) == 0 else {
            stop("Composer stopped")
            return false
         }
         buffer.frameLength = count
         for index in 0..<Int(count) {
            channels[0][index] = samples[2 * index]
            channels[1][index] = samples[2 * index + 1]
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
      state.frame = end
      state.cue = first.cue
      state.samples = first.samples
      state.motion.advance(frame: end, rate: rate, event: first.event)
      if let boundary = state.boundary, end > boundary {
         state.boundary = nil
         state.message = "Playing"
      }
      state.lateCallbacks = clock.lateCallbacks
      if fill() { send() }
   }
}
