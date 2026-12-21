/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Foundation;


namespace Unda22;

/// <summary>Measure listening notes against the production controls.</summary>
public sealed partial class MainWindow
{
   /// <summary>Exercise silence, direction requests, scored changes and long clocks.</summary>
   private static PlaybackInfo[] NoteSequence(PlaybackInfo held) =>
      [
         Cue(0, 0) with { Position = 0, State = PlaybackState.Paused },
         Cue(0, 0x2d003926), Cue(1, 0x2d000026) with { Pending = PhraseRequest.Hold },
         Cue(1, 0x2d000026) with { Pending = PhraseRequest.Flow, State = PlaybackState.Paused },
         held with { CurrentMusic = 0, UpcomingMusic = 0 },
         held, held with { State = PlaybackState.Paused },
         held with { Mode = PhraseRequest.ModeLessMelody, PendingMode = PhraseRequest.ModeDeepFocus },
         held with { Mode = PhraseRequest.ModeDeepFocus, PendingMode = PhraseRequest.ModeLessMelody },
         held with { Mode = PhraseRequest.ModeLessMelody },
         held with { CurrentMusic = 0x20157a23, UpcomingMusic = 0x01000035 },
         Cue(17, 0x2d000026) with { Held = 1, Pending = PhraseRequest.Flow },
         held with { Pending = PhraseRequest.Hold }, held with { Pending = PhraseRequest.Hold, State = PlaybackState.Paused },
         Cue(33, 0x32000026), Cue(47, 0x3600001c) with { Pending = PhraseRequest.Move },
         Cue(49, 0x36000026), Cue(572, 0xef453926), Cue(752, 0x44003d23), Cue(800, 0x55004026), Cue(896, 0xa9454026),
         Cue(0, 0x2d003926) with { CurrentMusic = 0x20175a23, UpcomingMusic = 0x20195a57 },
         Cue(112, 0) with { CurrentMusic = 0x41152a5c, UpcomingMusic = 0x41552a23 },
         Cue(296, 0) with { CurrentMusic = 0x89552a33, UpcomingMusic = 0x88e7ac32 },
         Cue(304, 0) with { CurrentMusic = 0x88e7ac32, UpcomingMusic = 0x89da7975 },
         Cue(712, 0) with { CurrentMusic = 0x41000035, UpcomingMusic = 0x402a723c },
         Cue(1328, 0) with { CurrentMusic = 0x8c4022c3, UpcomingMusic = 0x8d405557 },
         Cue(3599, 0x2d003926), Cue(3600, 0x2d003926), Cue(90061, 0x2d003926),
      ];



   /// <summary>Exercise live one-way bindings after the normal text enlargement, including held and queued states.</summary>
   private async Task CheckNotesAsync(RenderTargetBitmap bitmap)
   {
      PlayerRoot.Height = 900;
      PlaybackInfo held = Cue(16, 0x2d003926) with { Held = 1, CurrentMusic = 0x20159a57, UpcomingMusic = 0x20157a23 };
      PlaybackInfo[] states = NoteSequence(held);
      TextBlock now = Note("Now");
      TextBlock next = Note("Next");
      foreach(Visibility artwork in new[] { Visibility.Visible, Visibility.Collapsed })
      {
         Artwork.Visibility = artwork;
         _settings.ShowNotes = true;
         ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
         Viewport.ChangeView(null, 0, null, disableAnimation: true);
         PlayerRoot.UpdateLayout();
         await bitmap.RenderAsync(PlayerRoot);
         if(NotesPanel.Visibility != Visibility.Visible)
         {
            throw new InvalidOperationException("DJ notes were missing in a tall window.");
         }
         FrameworkElement[] anchors = [Heading, StayButton, MoveButton, Transport, VolumeSlider, Readout, QuitButton];
         if(artwork == Visibility.Visible)
         {
            anchors = [.. anchors, Artwork];
         }
         Rect[] positions = [.. anchors.Select(NoteBounds)];
         foreach(PlaybackInfo state in states)
         {
            _sample.Snapshot = state;
            Model.Refresh();
            PlayerRoot.UpdateLayout();
            // Measure every layout. Only the two saved examples need a compositor frame.
            var notes = ListeningNotes.From(state);
            CheckClock(state.Position);
            CheckGuide(now, next, notes);
            CheckPositions(anchors, positions, now, next);
            if(state.CurrentMusic == 0x41152a5c && artwork == Visibility.Collapsed)
            {
               await bitmap.RenderAsync(PlayerRoot);
               await CaptureAsync(bitmap, "entrance");
            }
            if(state == held && artwork == Visibility.Visible)
            {
               await bitmap.RenderAsync(PlayerRoot);
               await CaptureAsync(bitmap, "held");
            }
         }
         _settings.ShowNotes = false;
         ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
         _sample.Snapshot = held;
         Model.Refresh();
         PlayerRoot.UpdateLayout();
         if(NotesPanel.Visibility != Visibility.Collapsed)
         {
            throw new InvalidOperationException("A new phrase exposed disabled notes.");
         }
      }
   }



   /// <summary>Keep hover and accessible descriptions in step with both visible lines.</summary>
   private void CheckGuide(TextBlock now, TextBlock next, ListeningNotes notes)
   {
      CheckText(now, notes.Now);
      CheckText(next, notes.Next);
      if(ToolTipService.GetToolTip(NotesPanel) is not ToolTip { Content: TextBlock guide } ||
         !string.Equals(guide.Text, notes.Detail, StringComparison.Ordinal) ||
         !string.Equals(AutomationProperties.GetHelpText(NotesPanel), notes.Detail, StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The DJ guide did not follow the visible notes.");
      }
   }



   /// <summary>Interrupt a held phrase in the player and also simulate waking while already paused.</summary>
   private async Task CheckOutputAsync(RenderTargetBitmap bitmap, double scale)
   {
      PlaybackInfo initial = _sample.Snapshot;
      double originalGain = Model.Volume;
      const double GainPercent = 37;
      Model.Volume = GainPercent;
      foreach(bool embedded in new[] { true, false })
      {
         Artwork.Visibility = embedded ? Visibility.Visible : Visibility.Collapsed;
         ArrangePlayer(PlayerRoot.Width, PlayerRoot.Height);
         Heading.FontSize *= scale;
         await CheckInterruptionAsync(bitmap, playing: true, rate: 96000, GainPercent);
         await CheckInterruptionAsync(bitmap, playing: false, rate: 48000, GainPercent);
      }
      _sample.Snapshot = initial;
      Model.Volume = originalGain;
      Model.Refresh();
   }



   /// <summary>Check an active disconnect and a wake from pause in each layout.</summary>
   private async Task CheckInterruptionAsync(RenderTargetBitmap bitmap, bool playing, uint rate, double gain)
   {
      string capture = (playing ? "loss" : "wake") + (Artwork.Visibility == Visibility.Visible ? "-embedded" : "");
      PlaybackInfo held = Cue(90061, 0x2d003926) with { Held = 1, SourceRate = rate, Position = 90061UL * rate };
      _sample.Snapshot = held;
      Model.Refresh();
      Viewport.ChangeView(null, 0, null, disableAnimation: true);
      PlayerRoot.UpdateLayout();
      await bitmap.RenderAsync(PlayerRoot);
      InterruptOutput(held, playing);
      PlayerRoot.UpdateLayout();
      await bitmap.RenderAsync(PlayerRoot);
      await CaptureAsync(bitmap, capture);
      CheckLayout();
      CheckClock(held.Position, rate);
      if(playing)
      {
         await CheckChangedFaultsAsync(bitmap, capture);
      }
      if(Viewport.ScrollableHeight > 1)
      {
         if(string.Equals(_args[2], "100", StringComparison.Ordinal) || string.Equals(_args[2], "125", StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"{capture} requires {Viewport.ScrollableHeight} pixels of scrolling.");
         }
         Viewport.ChangeView(null, Viewport.ScrollableHeight, null, disableAnimation: true);
         PlayerRoot.UpdateLayout();
         await bitmap.RenderAsync(PlayerRoot);
         await CaptureAsync(bitmap, capture + "-end");
      }
      CheckOutputAction(held, gain);
   }



   /// <summary>Check the bound property used to raise the live event, even when the label stays Paused.</summary>
   private void InterruptOutput(PlaybackInfo held, bool playing)
   {
      if(!playing)
      {
         Model.Pause();
         Model.SuspendOutput();
      }
      int changes = 0;
      long token = Feedback.RegisterPropertyChangedCallback(AutomationProperties.NameProperty, (_, _) => ++changes);
      try
      {
         PlaybackState state = playing ? PlaybackState.Lost : PlaybackState.Paused;
         int error = playing ? unchecked((int)0x88890004) : 0;
         _sample.Snapshot = held with { State = state, Active = 0, MixRate = 0, DeviceError = error };
         Model.Refresh();
         Model.MediaRequest(playing: true);
         var status = new TextBlockAutomationPeer(Feedback);
         string prompt = playing ? "Output lost. Reconnect. Press Play." : "Check your audio output. Press Play.";
         if(changes != 1 || status.GetLiveSetting() != AutomationLiveSetting.Polite || Model.MediaKeysEnabled
            || !string.Equals(Feedback.Text, "Paused", StringComparison.Ordinal)
            || !string.Equals(OutputAdvice.Text, prompt, StringComparison.Ordinal)
            || !string.Equals(status.GetName(), "Playback paused. " + prompt, StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Expected one output warning, got {changes} changes and '{status.GetName()}'.");
         }
      }
      finally
      {
         Feedback.UnregisterPropertyChangedCallback(AutomationProperties.NameProperty, token);
      }
   }



   /// <summary>Change the reported error while paused. A repeated poll must not announce the same fault twice.</summary>
   private async Task CheckChangedFaultsAsync(RenderTargetBitmap bitmap, string capture)
   {
      int changes = 0;
      long token = Feedback.RegisterPropertyChangedCallback(AutomationProperties.NameProperty, (_, _) => ++changes);
      try
      {
         Check(0x88890008, "format");
         Check(0x80070490, "default output");
         Check(0x88890010, "Windows Audio");
         Check(0x8889000A, "Output busy");
         await bitmap.RenderAsync(PlayerRoot);
         await CaptureAsync(bitmap, capture + "-busy");
         Check(0x88890004, "Output lost");
      }
      finally
      {
         Feedback.UnregisterPropertyChangedCallback(AutomationProperties.NameProperty, token);
      }

      /////////////////////////////////////////////////////////////////
      // Check the displayed wording for the supplied musical state. //
      /////////////////////////////////////////////////////////////////
      void Check(uint error, string hint)
      {
         changes = 0;
         _sample.Snapshot = _sample.Snapshot with { DeviceError = unchecked((int)error) };
         Model.Refresh();
         Model.MediaRequest(playing: true);
         PlayerRoot.UpdateLayout();
         CheckLayout();
         if(Viewport.ScrollableHeight > 1 && _args[2] is "100" or "125")
         {
            throw new InvalidOperationException($"{hint} requires {Viewport.ScrollableHeight} pixels of scrolling.");
         }
         if(changes != 1 || Model.MediaKeysEnabled || Model.IsPlaying || !OutputAdvice.Text.Contains(hint, StringComparison.Ordinal) ||
            !string.Equals(AutomationProperties.GetName(Feedback), "Playback paused. " + OutputAdvice.Text, StringComparison.Ordinal))
         {
            throw new InvalidOperationException($"Expected a single paused status for {hint}, found {changes} changes and '{OutputAdvice.Text}'.");
         }
      }
   }



   /// <summary>Require the instruction and Play together, then reconnect at another mix rate without losing the held phrase.</summary>
   private void CheckOutputAction(PlaybackInfo held, double gain)
   {
      if(!OutputAdvice.Text.Contains("Play", StringComparison.Ordinal)
         || NoteBounds(OutputAdvice).Bottom > PlayerRoot.ActualHeight + 1 || NoteBounds(Transport).Top < NoteBounds(Viewport).Top - 1
         || !Transport.IsEnabled || !string.Equals(new ButtonAutomationPeer(Transport).GetName(), "Play", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("The output instruction and Play must be reachable together.");
      }
      if(Model.Volume != gain || _sample.Snapshot.Held != held.Held || _sample.Snapshot.Position != held.Position)
      {
         throw new InvalidOperationException("The interruption changed the held music, position or gain.");
      }
      Transport.Command.Execute(null);
      if(_sample.Snapshot.State != PlaybackState.Playing || OutputAdvice.Visibility != Visibility.Collapsed
         || _sample.Snapshot.Position != held.Position || _sample.Snapshot.Held != held.Held || Model.Volume != gain)
      {
         throw new InvalidOperationException("Explicit Play did not retry the output.");
      }
      _sample.Snapshot = _sample.Snapshot with { Active = 1, MixRate = 96000, Position = held.Position + held.SourceRate, DeviceError = 0 };
      Model.Refresh();
      PlayerRoot.UpdateLayout();
      CheckLayout();
      CheckClock(_sample.Snapshot.Position, held.SourceRate);
      if(!string.Equals(Feedback.Text, "Playing", StringComparison.Ordinal) || Model.Volume != gain
         || !string.Equals(Model.HoldLabel, "Release", StringComparison.Ordinal)
         || !QualityLabel.Text.EndsWith("Windows\u00A0mix 96\u00A0kHz", StringComparison.Ordinal))
      {
         throw new InvalidOperationException("Playback did not restore the held music, gain and current mix.");
      }
   }



   /// <summary>Require a readable clock that does not announce each tick or collide with the transport state.</summary>
   private void CheckClock(ulong position, uint rate = 96000)
   {
      var time = TimeSpan.FromSeconds((long)(position / rate));
      string expected = FormattableString.Invariant($"{(int)time.TotalHours}:{time:mm\\:ss}");
      var peer = new TextBlockAutomationPeer(ElapsedTime);
      Rect clock = NoteBounds(ElapsedTime);
      if(ElapsedTime.IsTextTrimmed || clock.Width <= 0 || clock.Right > PlayerRoot.ActualWidth + 1 || clock.Left < NoteBounds(Feedback).Right
         || !string.Equals(ElapsedTime.Text, expected, StringComparison.Ordinal)
         || !string.Equals(peer.GetName(), "Elapsed listening time " + expected, StringComparison.Ordinal)
         || peer.GetLiveSetting() != AutomationLiveSetting.Off)
      {
         throw new InvalidOperationException($"Invalid elapsed clock '{ElapsedTime.Text}' at {clock}.");
      }
   }



   /// <summary>Measure against the window so a change in the scroll offset also counts as movement.</summary>
   private Rect NoteBounds(FrameworkElement item) =>
      item.TransformToVisual(PlayerRoot).TransformBounds(new Rect(0, 0, item.ActualWidth, item.ActualHeight));



   /// <summary>Check the entire player during transitions, including the space allocated to both text rows.</summary>
   private void CheckPositions(FrameworkElement[] anchors, Rect[] positions, TextBlock now, TextBlock next)
   {
      if(NoteBounds(now).Bottom > NoteBounds(next).Top + 1 || (Grid.GetColumn(Controls) == 0 && NoteBounds(next).Bottom > NoteBounds(StayButton).Top + 1))
      {
         throw new InvalidOperationException("Notes overlap another row.");
      }
      for(int i = 0; i < anchors.Length; ++i)
      {
         Rect start = positions[i];
         Rect box = NoteBounds(anchors[i]);
         if(Math.Abs(box.X - start.X) > 1 || Math.Abs(box.Y - start.Y) > 1 ||
            Math.Abs(box.Width - start.Width) > 1 || Math.Abs(box.Height - start.Height) > 1)
         {
            throw new InvalidOperationException($"During '{now.Text}' / '{next.Text}', {anchors[i].Name} moved from {start} to {box}.");
         }
      }
   }



   /// <summary>Replay the native event words for seed 22, sampled 25 ms into each indicated second.</summary>
   private static PlaybackInfo Cue(ulong seconds, uint word) => new()
   {
      SourceRate = 96000,
      MixRate = 44100,
      State = PlaybackState.Playing,
      Active = 1,
      MusicalEvent = word,
      Position = seconds * 96000 + 2400,
   };



   /// <summary>Find the displayed note by its public automation identifier.</summary>
   private TextBlock Note(string id) => NotesPanel.Children.OfType<TextBlock>().Single(block =>
      string.Equals(AutomationProperties.GetAutomationId(block), id, StringComparison.Ordinal));



   /// <summary>Require complete, readable cues without an automatic announcement on each bar.</summary>
   private static void CheckText(TextBlock block, string expected)
   {
      var peer = new TextBlockAutomationPeer(block);
      if(block.IsTextTrimmed || block.ActualWidth <= 0 || block.ActualHeight <= 0 ||
         !string.Equals(block.Text, expected, StringComparison.Ordinal) || !string.Equals(peer.GetName(), expected, StringComparison.Ordinal) ||
         peer.GetLiveSetting() != AutomationLiveSetting.Off)
      {
         throw new InvalidOperationException($"Expected readable note '{expected}', got '{block.Text}' with accessible name '{peer.GetName()}'.");
      }
   }
}
