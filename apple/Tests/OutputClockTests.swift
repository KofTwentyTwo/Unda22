// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Testing
@testable import Unda22Mac

@Test func stopRejectsPendingDeviceCompletions() {
   var clock = OutputClock()
   let original = clock.generation
   let accepted1 = clock.accept(token: original, end: 1200, now: 1)
   #expect(accepted1)
   clock.invalidate()
   let accepted2 = clock.accept(token: original, end: 2400, now: 2)
   #expect(!accepted2)
   let resumed = clock.generation
   let accepted3 = clock.accept(token: resumed, end: 1200, now: 3)
   #expect(!accepted3)
   let accepted4 = clock.accept(token: resumed, end: 2400, now: 900_000_000)
   #expect(accepted4)
   #expect(clock.lateCallbacks == 0)
   let accepted5 = clock.accept(token: resumed, end: 3600, now: 1_200_000_000)
   #expect(accepted5)
   #expect(clock.lateCallbacks == 1)
}
