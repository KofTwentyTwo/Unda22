// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import CoreAudio
import MediaPlayer
import SwiftUI
import UndaEclipse

/// One audio session for the player, menu bar and separate display.
@MainActor @Observable
final class Player {
   let rate: UInt32
   let display: DisplayFeed
   var playing = false
   var music = Listening()
   var guide = Listening().notes(0)
   var clock = "00:00:00"
   var output = 0
   var notice = ""
   var warning: String?
   var log = ActivityLog()
   var panel: Panel?
   var fullScreen = false
   @ObservationIgnored weak var window: NSWindow?
   @ObservationIgnored private var monitored = false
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
      let khz = Double(output) / 1000
      let destination = output > 0 ? "\(khz.formatted(.number.precision(.fractionLength(0...2)))) kHz" : "on Play"
      return "Source \(rate / 1000) kHz float   ·   Output \(destination)"
   }

   init() {
      let lowRate = CommandLine.arguments.contains("--48k") || UserDefaults.standard.integer(forKey: "quality") == 48000
      rate = lowRate ? 48000 : 96000
      display = DisplayFeed(rate: Int(rate))
      display.select(visual)
      volume = min(1, max(0, saved))
      audio.volume(Float(volume))
      log.record(clock, "Blue Hour · \(rate / 1000) kHz · stereo float · engine 3fba6dd")
      log.record(clock, "Visuals · \(visual.rawValue) · \(Renderer.shared == nil ? "Off" : "Metal")")
      if Renderer.shared == nil { log.record(clock, "Metal unavailable. Audio still works.", error: true) }
      monitorOutput()
      connectRemotes()
   }

   private func monitorOutput() {
      var address = AudioObjectPropertyAddress(
         mSelector: kAudioHardwarePropertyDefaultOutputDevice,
         mScope: kAudioObjectPropertyScopeGlobal, mElement: kAudioObjectPropertyElementMain)
      let output = audio
      monitored =
         AudioObjectAddPropertyListenerBlock(
            AudioObjectID(kAudioObjectSystemObject), &address, nil
         ) { _, _ in output.routeChanged() } == noErr
      if !monitored {
         warning = "Output monitoring unavailable"
         log.record(clock, "Output monitoring unavailable", error: true)
      }
      let workspace = NSWorkspace.shared.notificationCenter
      for name in [NSWorkspace.willSleepNotification, NSWorkspace.didWakeNotification] {
         workspace.addObserver(forName: name, object: nil, queue: nil) { _ in output.routeChanged() }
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
      if state.outputRate != output {
         output = state.outputRate
         if output > 0 { log.record(clock, "\(format) · \(state.channels) channels") }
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
      if monitored && warning != state.warning {
         warning = state.warning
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
      guard monitored else { return }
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
