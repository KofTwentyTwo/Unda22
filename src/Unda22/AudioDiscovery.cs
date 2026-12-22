/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;
using KofTwentyTwo.AppKit.Logging;
using Windows.Devices.Enumeration;
using Windows.Media.Devices;


namespace Unda22;

/// <summary>One bounded inventory for the splash and local activity log. Never open an audio stream.</summary>
internal sealed record AudioDiscovery(string[]? Outputs, string[]? Inputs)
{
   // Windows SDK mmdeviceapi.h, PKEY_AudioEngine_DeviceFormat and PKEY_AudioEndpoint_FormFactor.



   /// <summary>Endpoint property containing the device format.</summary>
   private const string FormatKey = "{F19F064D-082C-4E27-BC73-6882A1BB8E4C} 0";



   /// <summary>Endpoint property identifying the physical device type.</summary>
   private const string FormKey = "{1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E} 0";



   /// <summary>Display both device classes even if one query failed.</summary>
   internal string Summary => $"{Describe(Outputs, "OUTPUT")}   ·   {Describe(Inputs, "INPUT")}";



   /// <summary>Keep missing device information distinct from a named device.</summary>
   private static string Describe(string[]? devices, string label) =>
      devices is null ? label + " SCAN UNAVAILABLE" : $"{devices.Length} {label}{(devices.Length == 1 ? "" : "S")}";



   /// <summary>Give both endpoint queries one bounded lifetime independent of the splash.</summary>
   internal static async Task<AudioDiscovery> ScanAsync(IActivityLog log,
      Func<DeviceClass, CancellationToken, Task<string[]>>? enumerate = null, TimeProvider? clock = null)
   {
      log.Info("Startup · Discovering audio outputs and inputs.");
      using var scan = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500), clock ?? TimeProvider.System);
      Task<string[]?> outputs = FindAsync(DeviceClass.AudioRender);
      Task<string[]?> inputs = FindAsync(DeviceClass.AudioCapture);
      var devices = new AudioDiscovery(await outputs, await inputs);
      log.Info($"Startup · {devices.Summary}.");
      return devices;

      /////////////////////////////////////////////////
      // Isolate discovery failures by device class. //
      /////////////////////////////////////////////////
      async Task<string[]?> FindAsync(DeviceClass kind)
      {
         CancellationToken token = scan.Token;
         try
         {
            return await Task.Run(() => enumerate is null ? ReadDevicesAsync(kind, log, token) : enumerate(kind, token), token).WaitAsync(token);
         }
         catch(Exception error)
         {
            log.Warning($"Startup · {kind} discovery failed or timed out (0x{error.HResult:X8}).");
            return null;
         }
      }
   }



   /// <summary>Collect endpoint names and roles without opening an audio stream.</summary>
   private static async Task<string[]> ReadDevicesAsync(DeviceClass kind, IActivityLog log, CancellationToken token)
   {
      bool output = kind == DeviceClass.AudioRender;
      string selector = output ? MediaDevice.GetAudioRenderSelector() : MediaDevice.GetAudioCaptureSelector();
      DeviceInformationCollection devices = await DeviceInformation.FindAllAsync(selector, [FormatKey, FormKey]).AsTask(token);
      string? media = Preferred(AudioDeviceRole.Default);
      string? communications = Preferred(AudioDeviceRole.Communications);
      var labels = new List<string>();
      foreach(DeviceInformation device in devices.Where(device => device.IsEnabled)
         .OrderByDescending(device => device.Id.Equals(media, StringComparison.OrdinalIgnoreCase))
         .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase))
      {
         token.ThrowIfCancellationRequested();
         string name = SafeName(device.Name);
         bool preferred = device.Id.Equals(media, StringComparison.OrdinalIgnoreCase);
         bool calls = device.Id.Equals(communications, StringComparison.OrdinalIgnoreCase);
         string roles = (preferred, calls) switch
         {
            (true, true) => "Default and communications",
            (true, false) => "Default",
            (false, true) => "Communications",
            _ => "Available",
         };
         labels.Add(preferred ? name + "  ·  Default" : name);
         string form = FormFactor(device.Properties.GetValueOrDefault(FormKey));
         string format = DescribeFormat(device.Properties.GetValueOrDefault(FormatKey) as byte[]);
         log.Info($"Startup · {(output ? "Output" : "Input")} {labels.Count} · {name} · {form} · {roles} · {format}.");
      }
      return [.. labels];

      ////////////////////////////////////////////////////////////////
      // Match the preferred device for the requested Windows role. //
      ////////////////////////////////////////////////////////////////
      string? Preferred(AudioDeviceRole role)
      {
         try
         {
            return output ? MediaDevice.GetDefaultAudioRenderId(role) : MediaDevice.GetDefaultAudioCaptureId(role);
         }
         catch(Exception error)
         {
            log.Warning($"Startup · {kind} {role} role unavailable (0x{error.HResult:X8}).");
            return null;
         }
      }
   }



   /// <summary>Device labels are user-editable. Preserve Unicode but never inject a second log entry.</summary>
   internal static string SafeName(string name)
   {
      string label = new string([.. name.Take(256).Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c)]).Trim();
      return label.Length == 0 ? "Unnamed device" : label;
   }



   /// <summary>Translate the optional endpoint property into a readable device type.</summary>
   private static string FormFactor(object? value) => value switch
   {
      0u => "Remote",
      1u => "Speakers",
      2u => "Line",
      3u => "Headphones",
      4u => "Microphone",
      5u => "Headset",
      6u => "Handset",
      7u => "Digital passthrough",
      8u => "S/PDIF",
      9u => "Digital display",
      _ => "Audio endpoint",
   };



   /// <summary>Read the configured WAVEFORMATEX, including valid bits in a larger extensible container.</summary>
   internal static string DescribeFormat(ReadOnlySpan<byte> bytes)
   {
      const string Unknown = "Configured format unavailable";
      if(bytes.Length < 16)
      {
         return Unknown;
      }
      ushort tag = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
      ushort channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
      uint hz = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
      ushort bits = BinaryPrimitives.ReadUInt16LittleEndian(bytes[14..]);
      if(channels == 0 || hz == 0 || bits == 0)
      {
         return Unknown;
      }
      string layout = "";
      if(tag == 0xFFFE)
      {
         if(bytes.Length < 40 || BinaryPrimitives.ReadUInt16LittleEndian(bytes[16..]) < 22)
         {
            return Unknown;
         }
         ushort valid = BinaryPrimitives.ReadUInt16LittleEndian(bytes[18..]);
         if(valid > 0 && valid < bits)
         {
            layout = $" ({valid} valid)";
         }
         var encoding = new Guid(bytes[24..40]);
         if(encoding == new Guid("00000001-0000-0010-8000-00aa00389b71"))
         {
            tag = 1;
         }
         else if(encoding == new Guid("00000003-0000-0010-8000-00aa00389b71"))
         {
            tag = 3;
         }
      }
      string codec = tag switch { 1 => "PCM", 3 => "float", _ => $"format 0x{tag:X4}" };
      return $"Configured {hz} Hz, {channels} ch, {bits}-bit {codec}{layout}";
   }
}
