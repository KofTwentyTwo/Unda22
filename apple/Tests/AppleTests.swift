// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Metal
import Testing
import UndaApple
import UndaEclipse

@Test func shader() throws {
   let device = try #require(MTLCreateSystemDefaultDevice())
   let library = try device.makeLibrary(source: Eclipse.source(), options: nil)
   #expect(library.functionNames.contains("eclipseVertex"))
   #expect(library.functionNames.contains("eclipseFragment"))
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
