/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */


using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Devices.Enumeration;


namespace Unda22;

public sealed partial class BlueHourOverlay
{
   internal Func<DeviceClass, CancellationToken, Task<string[]>> Enumerate { get; init; } = ReadDevicesAsync;



   /// <summary>Read endpoint metadata only. Never open a stream or persist endpoint names.</summary>
   internal static async Task<string[]> ReadDevicesAsync(DeviceClass kind, CancellationToken token)
   {
      DeviceInformationCollection devices = await DeviceInformation.FindAllAsync(kind).AsTask(token);
      return [.. devices.Where(device => device.IsEnabled).OrderByDescending(device => device.IsDefault)
         .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
         .Select(device => device.Name + (device.IsDefault ? "  ·  Default" : ""))];
   }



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
         _log.Info("Startup · Discovering audio outputs and inputs.");
         using var scan = CancellationTokenSource.CreateLinkedTokenSource(token);
         scan.CancelAfter(Math.Min(1500, _duration / 2));
         Task<string[]?> outputs = FindAsync(DeviceClass.AudioRender, scan.Token);
         Task<string[]?> inputs = FindAsync(DeviceClass.AudioCapture, scan.Token);
         await Task.Delay(Math.Min(350, _duration / 5), token);
         Stage.Text = "FINDING AUDIO DEVICES";
         string[]? render = await outputs;
         token.ThrowIfCancellationRequested();
         AppendDevices("OUT", render);
         string[]? capture = await inputs;
         token.ThrowIfCancellationRequested();
         AppendDevices("IN", capture);
         Stage.Text = $"{Describe(render, "OUTPUT")}   ·   {Describe(capture, "INPUT")}";
         _log.Info($"Startup · {Stage.Text}.");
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



   private async Task<string[]?> FindAsync(DeviceClass kind, CancellationToken token)
   {
      try
      {
         return await Enumerate(kind, token).WaitAsync(token);
      }
      catch(Exception)
      {
         if(!_closed)
         {
            _log.Warning($"Startup · {kind} discovery failed or timed out.");
         }
         return null;
      }
   }



   private static string Describe(string[]? devices, string label) =>
      devices is null ? label + " SCAN UNAVAILABLE" : $"{devices.Length} {label}{(devices.Length == 1 ? "" : "S")}";



   private void AppendDevices(string label, string[]? devices)
   {
      string[] names = devices switch { null => ["Discovery unavailable"], [] => ["No devices found"], _ => devices };
      foreach(string name in names)
      {
         var row = new Grid { ColumnSpacing = 10 };
         row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
         row.ColumnDefinitions.Add(new ColumnDefinition());
         row.Children.Add(new TextBlock
         {
            Text = label,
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
