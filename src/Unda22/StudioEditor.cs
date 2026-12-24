/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

internal sealed class StudioEditor
{
   internal StackPanel Body { get; } = new() { Spacing = 10, Padding = new Thickness(0, 0, 14, 0) };
   internal TextBlock Message { get; } = new() { TextWrapping = TextWrapping.Wrap };
   internal StackPanel Actions { get; } = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
   private readonly ComboBox _presets = new() { Header = "Sound", DisplayMemberPath = nameof(StudioPreset.Name), HorizontalAlignment = HorizontalAlignment.Stretch };
   private readonly TextBox _name = new() { Header = "Variation name", MaxLength = 48 };
   private readonly ComboBox _duration = new() { Header = "Total listening minutes", IsEditable = true };
   private readonly Slider[] _sliders;
   private readonly StudioStore _studio;
   private readonly Action _update;


   internal StudioEditor(PlayerViewModel model, StudioStore studio, Action save, Action update)
   {
      _studio = studio;
      _update = update;
      _duration.Text = model.Minutes == 0 ? "Endless" : model.Minutes.ToString(CultureInfo.InvariantCulture);
      foreach(string option in new[] { "Endless", "25", "45", "60", "90", "120" })
      {
         _duration.Items.Add(option);
      }
      Body.Children.Add(_presets);
      Body.Children.Add(_name);
      var library = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
      Body.Children.Add(library);
      Body.Children.Add(_duration);
      string[] labels = ["Energy · pulse", "Melody · lead notes", "Warmth · lower plucks", "Depth · low chords",
         "Complexity · offbeats", "Evolution · new turns", "Emotion · higher answers", "Familiarity · returning motifs"];
      _sliders = labels.Select(label => new Slider { Header = label, Minimum = 0, Maximum = 100, StepFrequency = 1 }).ToArray();
      foreach(Slider slider in _sliders)
      {
         Body.Children.Add(slider);
      }
      StudioTone previous = model.Requested;
      int previousMinutes = model.Minutes;
      LoadTone(previous);
      ConfigureLibrary(library);
      ConfigureActions(model, previous, previousMinutes, save);
   }



   private void ConfigureLibrary(StackPanel library)
   {
      _presets.SelectionChanged += (_, _) =>
      {
         if(_presets.SelectedItem is StudioPreset selected)
         {
            _name.Text = selected.Name;
            LoadTone(selected.Tone);
         }
      };
      _presets.ItemsSource = StudioPreset.Catalog;
      Try(() => RefreshPresets(null));
      Add(library, "Save copy", () =>
      {
         _studio.Store(_name.Text.Trim(), ReadTone());
         RefreshPresets(_name.Text.Trim());
      });
      Add(library, "Update", () =>
      {
         _studio.Store(_name.Text.Trim(), ReadTone(), Selected());
         RefreshPresets(_name.Text.Trim());
      });
      Add(library, "Remove", () =>
      {
         _studio.Remove(Selected());
         RefreshPresets(null);
      });
   }



   private void ConfigureActions(PlayerViewModel model, StudioTone previous, int previousMinutes, Action save)
   {
      Add(Actions, "Apply", () =>
      {
         if(!string.Equals(_duration.Text, "Endless", StringComparison.OrdinalIgnoreCase) &&
            (!int.TryParse(_duration.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) || parsed is < 1 or > 240))
         {
            throw new InvalidOperationException("Enter 1–240 minutes or Endless.");
         }
         int minutes = int.TryParse(_duration.Text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : 0;
         StudioTone before = model.Requested;
         int beforeMinutes = model.Minutes;
         model.ApplyStudio(ReadTone(), minutes);
         previous = before;
         previousMinutes = beforeMinutes;
         save();
      });
      Add(Actions, "Undo", () =>
      {
         model.ApplyStudio(previous, previousMinutes);
         LoadTone(previous);
         _duration.Text = previousMinutes == 0 ? "Endless" : previousMinutes.ToString(CultureInfo.InvariantCulture);
         save();
      });
      Add(Actions, "Reset", () => LoadTone(StudioTone.Original));
      Add(Actions, "Continue", () =>
      {
         model.ApplyStudio(model.Requested, 0);
         _duration.Text = "Endless";
         save();
      });
   }
   private string Selected() => (_presets.SelectedItem as StudioPreset)?.Name ?? throw new InvalidOperationException("Select a variation.");

   private void RefreshPresets(string? selected)
   {
      StudioPreset[] all = StudioPreset.Catalog.Concat(_studio.Variations()).ToArray();
      _presets.ItemsSource = all;
      _presets.SelectedItem = all.FirstOrDefault(p => string.Equals(p.Name, selected, StringComparison.Ordinal));
   }

   private void Try(Action command)
   {
      try
      {
         Message.Text = string.Empty;
         command();
         _update();
      }
      catch(Exception error) when(error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or InvalidOperationException)
      {
         Message.Text = error is InvalidOperationException ? error.Message : "Check variations.json and local storage. Built-ins remain available.";
      }
   }

   private void Add(StackPanel row, string label, Action command)
   {
      var button = new Button { Content = label };
      button.Click += (_, _) => Try(command);
      row.Children.Add(button);
   }

   private void LoadTone(StudioTone tone)
   {
      int[] values = tone.Values();
      for(int i = 0; i < _sliders.Length; ++i)
      {
         _sliders[i].Value = values[i];
      }
   }

   private StudioTone ReadTone()
   {
      int[] v = _sliders.Select(s => (int)s.Value).ToArray();
      return new StudioTone(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7]);
   }
}
