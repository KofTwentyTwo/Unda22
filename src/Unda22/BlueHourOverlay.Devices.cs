/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;


namespace Unda22;

public sealed partial class BlueHourOverlay
{
   internal Task<AudioDiscovery>? Discovery { get; init; }



   private string EngineName() => _snapshot().SourceRate switch
   {
      96000 => "96 kHz synth  ·  WASAPI",
      48000 => "48 kHz synth  ·  WASAPI",
      _ => "Audio engine unavailable",
   };



   /// <summary>Bound discovery by the AppKit splash time. A device or driver cannot hold up the player.</summary>
   private async Task DiscoverAsync(CancellationToken token)
   {
      try
      {
         var elapsed = Task.Delay(_duration, token);
         Progress.Value += 1;
         if(Scene.Visibility == Visibility.Visible)
         {
            Modules.Text = EngineName() + "  ·  Loading visuals…";
         }
         Task<AudioDiscovery> scan = Discovery ?? AudioDiscovery.ScanAsync(_log);
         await Task.Delay(Math.Min(350, _duration / 5), token);
         Stage.Text = "FINDING AUDIO DEVICES";
         AudioDiscovery devices = await scan.WaitAsync(token);
         token.ThrowIfCancellationRequested();
         AppendDevices("OUT", devices.Outputs);
         AppendDevices("IN", devices.Inputs);
         Stage.Text = devices.Summary;
         await ScrollDevicesAsync(token);
         await elapsed;
      }
      catch(OperationCanceledException) when(token.IsCancellationRequested)
      {
         // The listener skipped the splash or closed the window.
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



   /// <summary>Page through long lists within the remaining time. All rows remain accessible.</summary>
   private async Task ScrollDevicesAsync(CancellationToken token)
   {
      Details.UpdateLayout();
      double page = Math.Max(1, Details.ViewportHeight - 20);
      int count = (int)Math.Ceiling(Details.ScrollableHeight / page);
      for(int i = 1; i <= count; ++i)
      {
         await Task.Delay(Math.Max(1, _duration / (2 * (count + 1))), token);
         Details.ChangeView(null, Math.Min(i * page, Details.ScrollableHeight), null, disableAnimation: true);
      }
   }
}
