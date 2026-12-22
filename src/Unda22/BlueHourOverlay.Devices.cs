/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;


namespace Unda22;

/// <summary>Present the local device inventory alongside the engine format.</summary>
public sealed partial class BlueHourOverlay
{
   /// <summary>Share the pending device query with the overlay.</summary>
   internal Task<AudioDiscovery>? Discovery { get; init; }



   /// <summary>Use one monotonic clock for the splash deadline and page changes.</summary>
   internal TimeProvider Clock { get; init; } = TimeProvider.System;



   /// <summary>Name the active synthesis rate independently of the Windows mixer.</summary>
   private string EngineName() => _snapshot().SourceRate switch
   {
      96000 => "96 kHz synth  ·  WASAPI",
      48000 => "48 kHz synth  ·  WASAPI",
      _ => "Audio engine unavailable",
   };



   /// <summary>Stop waiting at the AppKit deadline while the shared scan finishes logging independently.</summary>
   private async Task DiscoverAsync(CancellationToken token)
   {
      try
      {
         long start = Clock.GetTimestamp();
         var elapsed = Task.Delay(TimeSpan.FromMilliseconds(_duration), Clock, token);
         Progress.Value += 1;
         if(Scene.Visibility == Visibility.Visible)
         {
            Modules.Text = EngineName() + "  ·  Loading visuals…";
         }
         Task<AudioDiscovery> scan = Discovery ?? AudioDiscovery.ScanAsync(_log);
         await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(350, _duration / 5)), Clock, token);
         if(!elapsed.IsCompleted && RemainingMilliseconds(start) > 0)
         {
            Stage.Text = "FINDING AUDIO DEVICES";
         }
         await Task.WhenAny(elapsed, scan);
         if(elapsed.IsCompleted || RemainingMilliseconds(start) <= 0)
         {
            return;
         }
         AudioDiscovery devices = await scan;
         token.ThrowIfCancellationRequested();
         AppendDevices("OUT", devices.Outputs);
         AppendDevices("IN", devices.Inputs);
         Stage.Text = devices.Summary;
         await ScrollDevicesAsync(start, token);
         await elapsed;
      }
      catch(OperationCanceledException) when(token.IsCancellationRequested)
      {
         ///////////////////////////////////////////////////////////
         // Skip and window close both release this view promptly. //
         ///////////////////////////////////////////////////////////
      }
      catch(Exception)
      {
         _log.Warning("Startup · Device list unavailable. Continue to the player.");
      }
      finally
      {
         Dispose();
      }
   }



   /// <summary>Group devices under their input or output heading.</summary>
   private void AppendDevices(string label, string[]? devices)
   {
      string[] names = devices switch { null => ["Discovery unavailable"], [] => ["No devices found"], _ => devices };
      foreach(string name in names)
      {
         var row = new Grid { ColumnSpacing = 10 };
         row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
         row.ColumnDefinitions.Add(new ColumnDefinition());
         row.Children.Add(new TextBlock
         {
            Text = label,
            MinWidth = 38,
            Foreground = (Brush)Sky.Resources["Gold"],
            FontSize = 11,
            CharacterSpacing = 100,
            VerticalAlignment = VerticalAlignment.Center,
         });
         TextBlock title = Caption(name);
         title.TextTrimming = TextTrimming.CharacterEllipsis;
         title.TextWrapping = TextWrapping.NoWrap;
         ToolTipService.SetToolTip(title, name);
         Grid.SetColumn(title, 1);
         row.Children.Add(title);
         Rows.Children.Add(row);
      }
      Progress.Value += 1;
   }



   /// <summary>Account for time spent waiting for Windows and the UI thread between pages.</summary>
   private int RemainingMilliseconds(long start) => _duration - (int)Clock.GetElapsedTime(start).TotalMilliseconds;



   /// <summary>Recheck layout on each page in case the listener resized the window.</summary>
   private async Task ScrollDevicesAsync(long start, CancellationToken token)
   {
      Details.UpdateLayout();
      int first = 0;
      while(Details.ScrollableHeight > 0)
      {
         (int advance, int delay) = DevicePage.Next(Rows.Children.Count - first, Details.ViewportHeight,
            Rows.Children[first].ActualSize.Y, Rows.Spacing, RemainingMilliseconds(start));
         if(advance == 0)
         {
            return;
         }
         await Task.Delay(TimeSpan.FromMilliseconds(delay), Clock, token);
         if(token.IsCancellationRequested || RemainingMilliseconds(start) <= 0)
         {
            return;
         }
         first += advance;
         double offset = Math.Min(Rows.Children[first].ActualOffset.Y, Details.ScrollableHeight);
         Details.ChangeView(null, offset, null, disableAnimation: true);
      }
   }
}
