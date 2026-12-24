// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Testing
import UndaEclipse

@testable import Unda22Mac

@Test(.timeLimit(.minutes(1)), arguments: [UInt32(48000), UInt32(96000)])
func chooseBeforeFirstPlay(rate: UInt32) async throws {
   let (snapshots, sink) = AsyncStream<PlaybackState>.makeStream()
   defer { sink.finish() }
   let player = Playback(rate: rate, seed: 22) { sink.yield($0) }
   player.direct(.deepFocus)
   player.pause()
   var updates = snapshots.makeAsyncIterator()
   let requested = try #require(await updates.next())
   #expect(!requested.playing && requested.frame == 0)
   #expect(requested.music.mode == .flow)
   #expect(requested.music.selected == .deepFocus)
}

@Test(.timeLimit(.minutes(1)), arguments: [UInt32(48000), UInt32(96000)])
func cancelAndDeferOnThePlaybackHead(rate: UInt32) async throws {
   let (snapshots, sink) = AsyncStream<PlaybackState>.makeStream()
   defer { sink.finish() }
   let player = Playback(rate: rate, seed: 22) { sink.yield($0) }
   player.toggleHold()
   player.toggleHold()
   player.direct(.deepFocus)
   player.toggleHold()
   player.pause()
   var updates = snapshots.makeAsyncIterator()
   let queued = try #require(await updates.next())
   #expect(queued.music.holdLabel == "Cancel hold" && !queued.music.held)
   let canceled = try #require(await updates.next())
   #expect(canceled.music.holdLabel == "Stay here" && canceled.notice.isEmpty)
   let mode = try #require(await updates.next())
   #expect(mode.notice == "Deep Focus queued · Press Play to hear it")
   let heldNext = try #require(await updates.next())
   #expect(heldNext.notice == "Deep Focus after Release or Move on")
   var paused = try #require(await updates.next())
   #expect(!paused.playing && paused.music == heldNext.music)
   let bar = UInt64(rate) * 2
   paused.confirm(frame: bar, rate: rate, cue: 0)
   #expect(!paused.music.held && paused.music.mode == .flow)
   paused.confirm(frame: bar + 1, rate: rate, cue: 0)
   #expect(paused.music.held && paused.music.mode == .flow)
   paused.music.request(.release, boundary: bar * 2)
   #expect(paused.music.holdLabel == "Keep holding")
   paused.music.request(.hold, boundary: bar * 2)
   paused.confirm(frame: bar * 2 + 1, rate: rate, cue: 0)
   #expect(paused.music.held && paused.music.mode == .flow)
   paused.music.request(.move, boundary: bar * 3)
   paused.confirm(frame: bar * 3 + 1, rate: rate, cue: 0)
   #expect(!paused.music.held && paused.music.mode == .deepFocus && paused.music.answering)
}

@Test func logCopiesOnlyTheVisibleRowsNewestFirst() {
   var log = ActivityLog()
   log.record("00:00:00", "Output check complete")
   log.record("00:00:01", "Audio interrupted", error: true)
   let frozen = log
   log.record("00:00:02", "No output", error: true)
   #expect(frozen.visible(errorsOnly: true).map(\.line) == ["00:00:01   Audio interrupted"])
   #expect(log.visible(errorsOnly: true).map(\.line) == ["00:00:02   No output", "00:00:01   Audio interrupted"])
   #expect(log.visible(errorsOnly: false).last?.line == "00:00:00   Output check complete")
}

@Test(.timeLimit(.minutes(1)))
func sleepingWhilePausedDoesNotReportDeviceLoss() async throws {
   let (snapshots, sink) = AsyncStream<PlaybackState>.makeStream()
   defer { sink.finish() }
   let player = Playback(rate: 48000, seed: 22) { sink.yield($0) }
   player.willSleep()
   player.pause()
   var updates = snapshots.makeAsyncIterator()
   let paused = try #require(await updates.next())
   #expect(!paused.playing && paused.warning == nil)
}

@Test(.timeLimit(.minutes(1)))
func outputChangeWarningSurvivesPauseAndModeChoice() async throws {
   let (snapshots, sink) = AsyncStream<PlaybackState>.makeStream()
   defer { sink.finish() }
   let player = Playback(rate: 48000, seed: 22) { sink.yield($0) }
   player.routeChanged()
   player.pause()
   player.direct(.lessMelody)
   var updates = snapshots.makeAsyncIterator()
   let changed = try #require(await updates.next())
   #expect(changed.warnings.output != nil && !changed.playing)
   let paused = try #require(await updates.next())
   #expect(paused.warnings.output == changed.warnings.output)
   let queued = try #require(await updates.next())
   #expect(queued.music.selected == .lessMelody && queued.music.mode == .flow)
   #expect(queued.warning == changed.warnings.output && queued.frame == 0)
}
