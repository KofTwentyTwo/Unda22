// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

/// Match Windows on first launch and when restoring a muted legacy profile.
public enum ListeningVolume {
   public static let initial = 0.2

   public static func restored(_ last: Double) -> Double {
      last > 0 && last <= 1 ? last : initial
   }
}

/// The engine's direction tokens and listening modes use separate request slots.
public enum Choice: UInt32, Sendable {
   case hold = 1, release, move, flow, deepFocus, lessMelody

   public static let modes: [Self] = [.flow, .deepFocus, .lessMelody]

   public var title: String {
      switch self {
      case .hold: "Stay here"
      case .release: "Release"
      case .move: "Move on"
      case .flow: "Flow"
      case .deepFocus: "Deep Focus"
      case .lessMelody: "Less melody"
      }
   }
}

/// Music requests must never hide a disconnected output or clear its recovery instruction.
public struct PlaybackWarnings: Sendable {
   public static let failedChange = "That change wasn’t available. Try again on the next bar."
   public var output: String?
   public var requestFailed = false
   public var message: String? { output ?? (requestFailed ? Self.failedChange : nil) }

   public init() {}
}

/// The renderer can be a block ahead of the listener. Apply a change only when
/// its first sample has passed the playback head, even after a pause or resize.
public struct Listening: Equatable, Sendable {
   private struct Request: Equatable, Sendable {
      let choice: Choice
      let boundary: UInt64
   }

   private var queue: [Request] = []
   private var deferred: Choice?
   private var answerEnd: UInt64?
   private var origin: UInt64 = 0
   private var section: UInt64 = 0
   public private(set) var held = false
   public private(set) var mode: Choice = .flow

   public init() {}

   public func notice(playing: Bool) -> String {
      if selected != mode && holdingNext { return "\(selected.title) after Release or Move on" }
      var changes: [String] = []
      if moving { changes.append("Move") }
      else if pending == .hold && !held { changes.append("Hold") }
      else if pending == .release && held { changes.append("Release") }
      if selected != mode { changes.append(selected.title) }
      guard !changes.isEmpty else { return "" }
      return changes.joined(separator: " + ") + (playing ? " on the next bar" : " queued · Press Play to hear it")
   }

   public var pending: Choice? { queue.last(where: { $0.choice.rawValue <= 3 })?.choice }
   public var selected: Choice { queue.last(where: { $0.choice.rawValue > 3 })?.choice ?? deferred ?? mode }
   public var moving: Bool { pending == .move }
   public var answering: Bool { answerEnd != nil }
   public var holdingNext: Bool { pending.map { $0 == .hold } ?? held }
   public var holdAction: Choice { holdingNext ? .release : .hold }

   public var holdLabel: String {
      if pending == .hold && !held { return "Cancel hold" }
      if pending == .release && held { return "Keep holding" }
      return held ? "Release" : "Stay here"
   }

   /// Coalesce only changes on the same downbeat. An already buffered bar still plays.
   public mutating func request(_ choice: Choice, boundary: UInt64) {
      let direction = choice.rawValue <= 3
      guard boundary != 0, !direction || !moving else { return }
      queue.removeAll { $0.boundary == boundary && ($0.choice.rawValue <= 3) == direction }
      queue.append(Request(choice: choice, boundary: boundary))
   }

   /// Merge a mode and direction together before testing whether a hold defers the mode.
   public mutating func advance(frame: UInt64, rate: UInt64) {
      while let first = queue.first, frame > first.boundary {
         let boundary = first.boundary
         while let request = queue.first, request.boundary == boundary {
            queue.removeFirst()
            switch request.choice {
            case .move:
               held = false
               origin = boundary
               answerEnd = boundary + 16 * rate
            case .hold:
               held = true
               answerEnd = nil
            case .release:
               if held { origin = boundary }
               held = false
            default:
               deferred = request.choice
            }
         }
         if !held, let next = deferred {
            mode = next
            deferred = nil
         }
      }
      if let end = answerEnd, frame > end { answerEnd = nil }
      section = frame > origin ? (frame - origin - 1) / (8 * rate) : 0
   }

   /// Return two short player lines and a frozen four-bar description for the guide.
   public func notes(_ cue: UInt64) -> Guide {
      let here = Part(UInt32(truncatingIfNeeded: cue))
      let ahead = Part(UInt32(cue >> 32))
      var now = here.present ? here.describe(section, opening: origin == 0) : "The opening pulse"
      if answering { now = "New bass and melody" }
      if held { now = here.present ? "Holding · \(here.bass)" : "Holding this groove" }
      if pending == .move {
         return Guide(now, "A new bass and a high reply", "On the next available bar, listen for a higher, offbeat answer over a new bass line. The reply lasts eight bars.")
      }
      if pending == .hold && !held {
         return Guide(now, "I’ll echo this groove", "The last chord echoes for one bar. The phrase then circles with small variations until Release.")
      }
      if pending == .release && held {
         return Guide(now, "Back to the build", "The set continues at the next available bar. Keep holding cancels this change.")
      }
      if held && !here.present {
         return Guide(now, "We’ll vary it until you release", "Listen for the chord echo before the groove repeats. Release lets the set move on.")
      }
      guard here.present, ahead.present else {
         return Guide(now, "Listen for the first pluck", "Blue Hour starts with a plucked figure over a moving bass. Press Play to follow the set.")
      }
      let next: String
      if held { next = ahead.figure }
      else if answering { next = section == 0 ? "One more reply, then space" : "Back to the set over \(ahead.root)" }
      else { next = here.forecast(ahead) }
      var detail = "\(here.description) \(here.continuation(ahead))"
      if held { detail += " Release lets the set move on." }
      return Guide(now, next, detail)
   }
}

/// A snapshot stays readable while the performance continues.
public struct Guide: Equatable, Sendable {
   public let now: String
   public let next: String
   public let detail: String

   init(_ now: String, _ next: String, _ detail: String) {
      self.now = now
      self.next = next
      self.detail = detail
   }
}

private struct Part {
   let word: UInt32
   let root: String
   let turn: String
   let pitches: [String]

   init(_ value: UInt32) {
      word = value
      let names = ["", "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"]
      func pitch(_ shift: Int) -> String {
         let index = Int((value >> shift) & 15)
         return index < names.count ? names[index] : ""
      }
      root = pitch(0)
      turn = pitch(4)
      pitches = [8, 12, 16].map(pitch).filter { !$0.isEmpty }
   }

   var present: Bool { !root.isEmpty }
   var voice: String { flag(22) ? "Lead" : "Pluck" }
   var notes: String { pitches.joined(separator: " · ") }
   var bass: String { root == turn || turn.isEmpty ? root : "\(root) to \(turn)" }
   var figure: String { pitches.isEmpty ? "Just the pulse and chords" : "\(voice) on \(notes)" }
   var ticks: UInt32 { word >> 27 & 3 }
   var description: String {
      let backing = root == turn ? "the bass stays on \(root)" : "the bass moves from \(bass)"
      return pitches.isEmpty ? "With the tune out of the way, \(backing)." : "Listen for \(notes) on the \(voice.lowercased()) as \(backing)."
   }

   func flag(_ bit: Int) -> Bool { word & (1 << bit) != 0 }

   func describe(_ section: UInt64, opening: Bool) -> String {
      guard let last = pitches.last else { return figure }
      if section == 0 && opening { return "Follow the opening pluck" }
      switch section % 5 {
      case 1 where word >> 29 == 7: return "At the crest of the build"
      case 1 where flag(25): return "Two octaves of lead"
      case 1 where flag(23): return "The melody answers itself"
      case 1: return "Bass on \(bass)"
      case 2 where flag(24): return "Space in the last bar"
      case 2 where flag(26): return "Plucks an octave apart"
      case 3: return "\(voice) over \(bass)"
      case 4 where ticks == 2: return "Hear the quick ticks?"
      case 4 where flag(20): return "\(voice) lifts to \(last)"
      case 4 where flag(21): return "\(voice) falls to \(last)"
      default: return figure
      }
   }

   func forecast(_ next: Part) -> String {
      guard let first = next.pitches.first else { return "Four bars without the tune" }
      if pitches.isEmpty { return "The \(next.voice.lowercased()) returns" }
      if voice != next.voice { return next.flag(22) ? "The lead comes in on \(first)" : "The pluck takes over" }
      if ticks != next.ticks { return next.ticks > ticks ? "Extra ticks between beats" : "The drums thin out" }
      if flag(25) != next.flag(25) { return next.flag(25) ? "A high octave joins the lead" : "The high lead drops out" }
      if flag(26) != next.flag(26) { return next.flag(26) ? "A higher pluck joins in" : "The high pluck drops out" }
      if flag(23) != next.flag(23) { return next.flag(23) ? "The lead answers itself" : "Just one bar of lead" }
      if next.flag(24) && !flag(24) { return "A bar for the chords to ring" }
      if next.root != turn { return "Bass moves from \(turn) to \(next.root)" }
      return next.figure
   }

   func continuation(_ next: Part) -> String {
      if next.pitches.isEmpty { return "Next, follow the bass on \(next.bass) for four bars without the tune." }
      if pitches == next.pitches {
         return "The \(next.voice.lowercased()) picks up the same notes over \(next.bass) in the next four bars."
      }
      return "Next, follow \(next.notes) on the \(next.voice.lowercased()) over \(next.bass)."
   }
}
