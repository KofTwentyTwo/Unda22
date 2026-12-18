/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Collections.Concurrent;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.EventHandlers;
using FlaUI.Core.Tools;


namespace Unda22.UiTests;

/// <summary>Observe only the test window. Reading a label alone does not prove Windows received a change event.</summary>
internal sealed class LiveRegionProbe : IDisposable
{
   private readonly ConcurrentQueue<(string Id, string Name)> _events = new();
   private readonly AutomationEventHandlerBase _subscription;



   internal LiveRegionProbe(Window player)
   {
      _subscription = player.RegisterAutomationEvent(player.Automation.EventLibrary.Element.LiveRegionChangedEvent,
         TreeScope.Descendants, (sender, _) => _events.Enqueue((sender.AutomationId, sender.Name)));
   }



   /// <summary>The event must come from the expected polite region with the complete current message.</summary>
   internal void Expect(AutomationElement region)
   {
      string id = region.AutomationId;
      string message = region.Name;
      Assert.False(string.IsNullOrWhiteSpace(message));
      Assert.Equal(LiveSetting.Polite, region.Properties.LiveSetting.Value);
      Assert.True(Retry.WhileTrue(() => _events.IsEmpty, TimeSpan.FromSeconds(3)).Success,
         $"Missing live region event for {id} ({message}).");
      Assert.True(_events.TryDequeue(out (string Id, string Name) announcement));
      Assert.Equal((id, message), announcement);
      Assert.Empty(_events);
   }



   /// <summary>Listening time should be readable on demand without competing with transport announcements.</summary>
   internal void ExpectSilentClock(AutomationElement clock)
   {
      Assert.Equal(LiveSetting.Off, clock.Properties.LiveSetting.Value);
      string id = clock.AutomationId;
      Assert.DoesNotContain(_events, change => string.Equals(change.Id, id, StringComparison.Ordinal));
   }



   public void Dispose() => _subscription.Dispose();
}
