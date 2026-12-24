/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;


namespace Unda22.Core;

/// <summary>Keep an incompatible library intact. Replace each local file only after a durable write.</summary>
public sealed class StudioStore(string directory)
{
   private readonly string _library = Path.Combine(directory, "variations.json");
   private readonly string _session = Path.Combine(directory, "journey.json");
   private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;



   public Journey? Resume()
   {
      Journey? result = Read(_session, StudioJson.Default.Journey);
      return result is null || result.Valid() ? result : throw new InvalidDataException("Choose New Journey to discard the incompatible session.");
   }



   public void Save(Journey journey)
   {
      ArgumentNullException.ThrowIfNull(journey);
      if(!journey.Valid())
      {
         throw new InvalidDataException("Session exceeds the recovery limits. Choose New Journey.");
      }
      Write(_session, journey, StudioJson.Default.Journey);
   }



   public IReadOnlyList<StudioPreset> Variations() => Load();



   private List<StudioPreset> Load()
   {
      List<StudioPreset> items = Read(_library, StudioJson.Default.ListStudioPreset) ?? [];
      var names = new HashSet<string>(StudioPreset.Catalog.Select(p => p.Name), Names);
      if(items.Count > 128 || items.Any(p => p is null || p.Version != 1 || !ValidName(p.Name) ||
         !names.Add(p.Name) || p.Tone is null || p.Tone.Values().Any(v => v is < 0 or > 100)))
      {
         throw new InvalidDataException("Incompatible variations. Move variations.json aside to start a new library.");
      }
      return items;
   }



   public void Store(string name, StudioTone tone, string? replacing = null)
   {
      ArgumentNullException.ThrowIfNull(tone);
      _ = tone.Pack();
      List<StudioPreset> items = Load();
      if(replacing is not null && items.RemoveAll(p => Names.Equals(p.Name, replacing)) != 1)
      {
         throw new InvalidOperationException("Only personal variations can be edited.");
      }
      if(!ValidName(name) || items.Count >= 128 || StudioPreset.Catalog.Concat(items).Any(p => Names.Equals(name, p.Name)))
      {
         throw new InvalidOperationException("Choose a unique name of 1–48 characters. Keep up to 128 variations.");
      }
      items.Add(new StudioPreset(1, name, tone));
      Write(_library, items, StudioJson.Default.ListStudioPreset);
   }



   public void Remove(string name)
   {
      List<StudioPreset> items = Load();
      if(items.RemoveAll(p => Names.Equals(name, p.Name)) != 1)
      {
         throw new InvalidOperationException("Select a personal variation.");
      }
      Write(_library, items, StudioJson.Default.ListStudioPreset);
   }



   private static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 48 &&
      string.Equals(name.Trim(), name, StringComparison.Ordinal) && !name.Any(char.IsControl);



   private static T? Read<T>(string path, JsonTypeInfo<T> type) where T : class
   {
      try
      {
         using FileStream file = File.OpenRead(path);
         if(file.Length > 131072)
         {
            throw new InvalidDataException("Studio file exceeds 128 KiB.");
         }
         return JsonSerializer.Deserialize(file, type) ?? throw new InvalidDataException("Missing Studio data.");
      }
      catch(FileNotFoundException) { return null; }
      catch(DirectoryNotFoundException) { return null; }
   }



   private static void Write<T>(string path, T data, JsonTypeInfo<T> type)
   {
      Directory.CreateDirectory(Path.GetDirectoryName(path)!);
      string temporary = path + ".tmp";
      using(var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
      {
         JsonSerializer.Serialize(file, data, type);
         file.Flush(flushToDisk: true);
      }
      File.Move(temporary, path, overwrite: true);
   }
}
