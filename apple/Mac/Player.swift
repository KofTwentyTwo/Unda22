// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import CoreAudio
import MediaPlayer
import SwiftUI
import UndaApple
import UndaEclipse

/// Keep registration identities until teardown without retaining the player.
private final class OutputMonitor {
   private var address = AudioObjectPropertyAddress(
      mSelector: kAudioHardwarePropertyDefaultOutputDevice,
      mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
   private let changed: AudioObjectPropertyListenerBlock
   private let workspace: NotificationCenter
   private let sleep: NSObjectProtocol
   private(set) var registered = false

   init(_ output: Playback, workspace: NotificationCenter) {
      self.workspace = workspace
      changed = { [weak output] _, _ in output?.routeChanged() }
      sleep = workspace.addObserver(forName: NSWorkspace.willSleepNotification, object: nil, queue: nil) {
         [weak output] _ in output?.willSleep()
      }
      registered = AudioObjectAddPropertyListenerBlock(
         AudioObjectID(kAudioObjectSystemObject), &address, nil, changed) == noErr
   }

   deinit {
      workspace.removeObserver(sleep)
      if registered {
         AudioObjectRemovePropertyListenerBlock(AudioObjectID(kAudioObjectSystemObject), &address, nil, changed)
      }
   }
}

/// One audio session for the player, menu bar and separate display.
@MainActor @Observable
final class Player {
   let rate: UInt32
   let display: DisplayFeed
   var playing = false
   var music = Listening()
   var guide = Listening().notes(0)
   var clock = "00:00:00"
   var output: OutputDetails?
   var notice = ""
   var warning: String?
   var log = ActivityLog()
   var panel: Panel?
   var fullScreen = false
   @ObservationIgnored weak var window: NSWindow?
   @ObservationIgnored private var monitor: OutputMonitor?
   @ObservationIgnored private var lastCue: UInt64 = 0
   @ObservationIgnored private var lastSecond: UInt64 = 0
   @ObservationIgnored private var gaps = 0
   @ObservationIgnored @AppStorage("volume") private var saved = ListeningVolume.initial
   @ObservationIgnored @AppStorage("restore") private var restore = ListeningVolume.initial
   @ObservationIgnored private lazy var audio = Playback(rate: rate) { [weak self] state in self?.update(state) }

   var volume = ListeningVolume.initial {
      didSet {
         if volume == 0 && oldValue > 0 { restore = oldValue }
         saved = volume
         audio.volume(Float(volume))
      }
   }

   var visual = Visual(rawValue: UserDefaults.standard.string(forKey: "visual") ?? "") ?? .sky {
      didSet {
         guard oldValue != visual else { return }
         UserDefaults.standard.set(visual.rawValue, forKey: "visual")
         display.select(visual)
         if visual == .off && fullScreen { toggleFullScreen() }
         log.record(clock, "Visuals · \(visual.rawValue)")
      }
   }

   var transport: String { playing ? "Pause" : "Play" }
   var status: String { playing ? "Playing" : "Paused" }
   var format: String {
      let destination = output?.label ?? "on Play"
      return "Source \(rate / 1000) kHz float   ·   Output \(destination)"
   }

   init() {
      let lowRate = CommandLine.arguments.contains("--48k") || UserDefaults.standard.integer(forKey: "quality") == 48000
      rate = lowRate ? 48000 : 96000
      display = DisplayFeed(rate: Int(rate))
      display.select(visual)
      volume = min(1, max(0, saved))
      audio.volume(Float(volume))
      log.record(clock, "\(buildLabel) · Engine ABI \(ua_engine_abi())")
      log.record(clock, "Blue Hour · \(rate / 1000) kHz · stereo float")
      log.record(clock, "Visuals · \(visual.rawValue) · \(Renderer.shared == nil ? "Off" : "Metal")")
      if Renderer.shared == nil { log.record(clock, "Metal unavailable. Audio still works.", error: true) }
      monitorOutput()
      connectRemotes()
   }

   private func monitorOutput() {
      monitor = OutputMonitor(audio, workspace: NSWorkspace.shared.notificationCenter)
      if monitor?.registered != true {
         warning = "Output monitoring unavailable"
         log.record(clock, "Output monitoring unavailable", error: true)
      }
   }

   private func connectRemotes() {
      let remote = MPRemoteCommandCenter.shared()
      remote.playCommand.addTarget { [weak self] _ in
         Task { @MainActor in self?.play(remote: true) }
         return .success
      }
      remote.pauseCommand.addTarget { [weak self] _ in
         Task { @MainActor in self?.audio.pause() }
         return .success
      }
      remote.togglePlayPauseCommand.addTarget { [weak self] _ in
         Task { @MainActor in self?.toggle(remote: true) }
         return .success
      }
   }

   private func update(_ state: PlaybackState) {
      let second = state.frame / UInt64(rate)
      let tick = second != lastSecond
      if tick {
         lastSecond = second
         clock = String(format: "%02llu:%02llu:%02llu", second / 3600, second / 60 % 60, second % 60)
      }
      display.update(state, visual: visual, tick: tick)
      if state.playing != playing {
         playing = state.playing
         MPNowPlayingInfoCenter.default().playbackState = playing ? .playing : .paused
         log.record(clock, status)
      }
      if state.output != output {
         output = state.output
         if let output { log.record(clock, "\(format) · \(output.channelLabel)") }
      }
      report(state)
      if state.cue != lastCue || state.music != music { follow(state) }
      if notice != state.notice { notice = state.notice }
   }

   private func report(_ state: PlaybackState) {
      if state.lateCallbacks != gaps {
         gaps = state.lateCallbacks
         log.record(clock, "Long output callback gaps · \(gaps)", error: true)
      }
      let current = state.warning ?? (monitor?.registered == true ? nil : "Output monitoring unavailable")
      if warning != current {
         warning = current
         if let warning { log.record(clock, warning, error: true) }
      }
      if let request = state.request { log.record(clock, request) }
   }

   private func follow(_ state: PlaybackState) {
      if state.music.mode != music.mode { log.record(clock, "Listening mode · \(state.music.mode.title)") }
      music = state.music
      lastCue = state.cue
      let lines = music.notes(lastCue)
      if guide != lines {
         guide = lines
         log.record(clock, "\(lines.now) · Next · \(lines.next)")
      }
   }

   private func play(remote: Bool) {
      guard monitor?.registered == true else { return }
      MPNowPlayingInfoCenter.default().nowPlayingInfo = [
         MPMediaItemPropertyTitle: "Blue Hour", MPMediaItemPropertyArtist: "Unda22",
         MPNowPlayingInfoPropertyIsLiveStream: true,
      ]
      audio.play(remote: remote)
   }

   func toggle(remote: Bool = false) {
      if playing { audio.pause(); return }
      play(remote: remote)
   }

   func mute() { volume = volume > 0 ? 0 : ListeningVolume.restored(restore) }
   func choose(_ choice: Choice) { audio.direct(choice) }
   func toggleHold() { audio.toggleHold() }
   func toggleFullScreen() { window?.toggleFullScreen(nil) }
}
