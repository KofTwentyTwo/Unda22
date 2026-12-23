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
