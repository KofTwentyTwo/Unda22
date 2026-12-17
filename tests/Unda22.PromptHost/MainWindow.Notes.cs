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

public sealed partial class MainWindow
{
   /// <summary>Exercise live one-way bindings after the normal text enlargement, including held and queued states.</summary>
   private async Task CheckNotesAsync(RenderTargetBitmap bitmap)
   {
      PlayerRoot.Height = 900;
      PlaybackInfo held = Cue(16, 0x2d003926) with { Held = 1 };
      PlaybackInfo[] states = [
         Cue(0, 0) with { Position = 0, State = PlaybackState.Paused },
         Cue(0, 0x2d003926), Cue(1, 0x2d000026) with { Pending = PhraseRequest.Hold },
         held, held with { State = PlaybackState.Paused },
         Cue(17, 0x2d000026) with { Held = 1, Pending = PhraseRequest.Flow },
         Cue(33, 0x32000026), Cue(47, 0x3600001c) with { Pending = PhraseRequest.Move },
         Cue(49, 0x36000026), Cue(572, 0xef453926), Cue(752, 0x44003d23), Cue(800, 0x55004026), Cue(896, 0xa9454026),
         Cue(3599, 0x2d003926), Cue(3600, 0x2d003926), Cue(90061, 0x2d003926),
      ];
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
            await bitmap.RenderAsync(PlayerRoot);
            var notes = ListeningNotes.From(state);
            CheckClock(state.Position);
            CheckText(now, notes.Now);
            CheckText(next, notes.Next);
            CheckPositions(anchors, positions, now, next);
            if(state == held && artwork == Visibility.Visible)
            {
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



   /// <summary>Require a readable clock that does not announce each tick or collide with the transport state.</summary>
   private void CheckClock(ulong position)
   {
      var time = TimeSpan.FromSeconds((long)(position / 96000));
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
