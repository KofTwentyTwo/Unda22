// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import Metal
import Testing
import UndaApple
import UndaEclipse

@Test func outputDiagnostics() {
   #expect(ua_engine_abi() == 3)
   #expect(OutputDetails(rate: 48000, channels: 0) == nil)
   #expect(OutputDetails(rate: 0, channels: 2) == nil)
   #expect(OutputDetails(rate: .nan, channels: 2) == nil)
   #expect(OutputDetails(rate: .infinity, channels: 2) == nil)
   #expect(OutputDetails(rate: 48000, channels: 2) != OutputDetails(rate: 48000, channels: 1))
   #expect(OutputDetails(rate: 44100, channels: 2)?.rate == 44100)
}

@Test func outputRecoveryOutranksSteering() {
   var warnings = PlaybackWarnings()
   warnings.requestFailed = true
   #expect(warnings.message == PlaybackWarnings.failedChange)
   warnings.output = "Output changed"
   #expect(warnings.message == "Output changed")
   warnings.requestFailed = false
   #expect(warnings.message == "Output changed")
   warnings.output = nil
   #expect(warnings.message == nil)
   var music = Listening()
   music.request(.move, boundary: 96000)
   #expect(music.notice(playing: false) == "Move queued · Press Play to hear it")
   #expect(music.notice(playing: true) == "Move on the next bar")
}

@Test func listeningVolume() {
   #expect(ListeningVolume.initial == 0.2)
   for invalid in [0.0, -0.01, 1.01, .nan, .infinity] {
      #expect(ListeningVolume.restored(invalid) == ListeningVolume.initial)
   }
   #expect(ListeningVolume.restored(0.64) == 0.64)
   #expect(ListeningVolume.restored(1) == 1)
}

@Test func shader() throws {
   let device = try #require(MTLCreateSystemDefaultDevice())
   let library = try device.makeLibrary(source: Eclipse.source(), options: nil)
   #expect(library.functionNames.contains("eclipseVertex"))
   #expect(library.functionNames.contains("eclipseFragment"))
   #expect(library.functionNames.contains("instrumentFragment"))
}

@Test(arguments: [UInt32(48000), UInt32(96000)])
func sourceClock(rate: UInt32) throws {
   let session = try #require(ua_create(22, rate))
   defer { ua_destroy(session) }
   let frames = rate / 40
   let capacity = Int(frames) * 2
   var samples = [Float](repeating: 0, count: capacity)
   #expect(ua_render(session, &samples, capacity, frames) == 0)
   var motion = Motion()
   motion.advance(frame: UInt64(frames), rate: rate, event: 0xff010120)
   let normal = motion.uniforms(width: 800, height: 600, reduced: false)
   #expect(normal.count == 9)
   #expect(normal[2] == 0.025 && normal[4] > 0.85 && normal[4] < 0.87)
   motion.advance(frame: 1, rate: rate, event: 0)
   #expect(motion.uniforms(width: 800, height: 600, reduced: false) == normal)
   let reduced = motion.uniforms(width: 800, height: 600, reduced: true)
   #expect(reduced[2] == 0 && reduced[4...6].allSatisfy { $0 == 0 })
   var boundary: UInt64 = 0
   #expect(ua_direct(session, 1, &boundary) == 0)
   #expect(boundary == UInt64(rate) * 2)
}

@Test func notesFromEngineWords() {
   #expect(passage(0).contains("pulse"))
   #expect(passage(0x52A77) == "Pluck   A · C♯ · E   /   Bass F♯")
   #expect(passage(0x52A77 | (1 << 22)).hasPrefix("Lead"))
}

@Test(arguments: [48000,96000])
func stereoMeasurements(rate: Int) throws {
   let meter = Meter(rate:rate)
   let n = rate == 48000 ? 4096 : 8192
   var data = [Float](repeating:0,count:n*2)
   #expect(meter.read(data,vu:false) == Array(repeating:0,count:24))
   for i in 0..<n { data[2*i] = 0.2 * sin(2 * Float.pi * 1000 * Float(i) / Float(rate)) }
   let vu = meter.read(data,vu:true)
   #expect(abs(vu[0] - 30.0/36) < 0.002)
   #expect(vu[1] == 0)
   let bands = meter.read(data,vu:false)
   let peak = try #require(bands.max())
   #expect(bands.firstIndex(of:peak) == 13)
}

@Test func directionsFollowSubmittedFrames() {
   var music = Listening()
   music.request(.hold, boundary: 96000)
   #expect(music.holdLabel == "Cancel hold" && !music.held)
   music.request(.release, boundary: 96000)
   #expect(music.holdLabel == "Stay here")
   music.request(.hold, boundary: 96000)
   music.request(.deepFocus, boundary: 96000)
   music.advance(frame: 96000, rate: 48000)
   #expect(!music.held)
   music.advance(frame: 96001, rate: 48000)
   #expect(music.held && music.mode == .flow)
   music.request(.release, boundary: 192000)
   #expect(music.holdLabel == "Keep holding")
   music.request(.hold, boundary: 192000)
   music.request(.lessMelody, boundary: 192000)
   music.request(.move, boundary: 192000)
   #expect(music.moving)
   music.advance(frame: 192001, rate: 48000)
   #expect(!music.held && !music.moving && music.mode == .lessMelody)
   #expect(music.answering)
   music.advance(frame: 192000 + 16 * 48000 + 1, rate: 48000)
   #expect(!music.answering)
}

@Test(arguments: [48000, 96000])
func submittedMeters(rate: Int) {
   let desk = Instruments(rate:rate)
   let size = rate == 48000 ? 4096 : 8192
   var data = [Float](repeating:0,count:size*2)
   for index in 0..<size { data[2*index] = 0.2 * sin(2 * Float.pi * 1000 * Float(index) / Float(rate)) }
   let frames = UInt64(rate)
   desk.update(data, frame:frames, visual:.vu, reduced:false)
   #expect(abs(desk.values[0] - 1.0) < 0.003 && desk.values[1] == 0)
   desk.update(data, frame:frames, visual:.spectrum, reduced:false)
   let band = Int(desk.values[13])
   #expect(band >> 8 > 140)
   let silence = [Float](repeating:0,count:data.count)
   desk.update(silence, frame:frames, visual:.spectrum, reduced:false)
   #expect(Int(desk.values[13]) == band)
   desk.update(silence, frame:frames+frames/5, visual:.spectrum, reduced:false)
   #expect(Int(desk.values[13]) >> 8 == band >> 8)
   #expect(Int(desk.values[13]) & 255 < band & 255)
   desk.update(silence, frame:3*frames, visual:.spectrum, reduced:false)
   #expect(desk.values[13] == 0)
}

@Test(arguments: [false, true])
func playerAppearance(systemDark: Bool) {
   func luminance(_ rgb: Int) -> Double {
      func linear(_ byte: Int) -> Double {
         let c = Double(byte & 255) / 255
         return c <= 0.04045 ? c / 12.92 : pow((c + 0.055) / 1.055, 2.4)
      }
      return 0.2126 * linear(rgb >> 16) + 0.7152 * linear(rgb >> 8) + 0.0722 * linear(rgb)
   }
   for (theme, expected) in [("System", systemDark), ("Light", false), ("Dark", true)] {
      let palette = PlayerPalette(theme: theme, systemDark: systemDark)
      #expect(palette.dark == expected)
      let ink = luminance(palette.ink)
      for fill in [palette.surface, palette.button] {
         let background = luminance(fill)
         let ratio = (max(ink, background) + 0.05) / (min(ink, background) + 0.05)
         #expect(ratio >= 7)
      }
   }
}
