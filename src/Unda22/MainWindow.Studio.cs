/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

public sealed partial class MainWindow
{
   private readonly StudioStore _studio = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Program.Product.Id, "Studio"));
   private string? _studioWarning;
   private TextBlock? _studioStatus;
   private ulong _savedBar;
   private bool _preserveSession;



   private Journey LoadJourney()
   {
      try
      {
         return _studio.Resume() ?? Journey.Fresh(_settings.Volume);
      }
      catch(Exception error) when(StorageError(error))
      {
         _preserveSession = true;
         _studioWarning = "Saved session unavailable. Choose New Journey to replace it.";
         return Journey.Fresh(_settings.Volume);
      }
   }



   private static bool StorageError(Exception error) => error is IOException or InvalidDataException or JsonException or UnauthorizedAccessException;



   private void SaveJourney(bool force)
   {
      if(_preserveSession || !Model.HasEngine)
      {
         return;
      }
      ulong bar = Model.Snapshot.Position / (2UL * Model.Snapshot.SourceRate);
      if(!force && bar == _savedBar)
      {
         return;
      }
      _savedBar = bar;
      try
      {
         _studio.Save(Model.Checkpoint());
      }
      catch(Exception error) when(StorageError(error))
      {
         _studioWarning = "Could not save the session. Check local storage or choose New Journey.";
      }
   }



   private Task ConfirmJourneyAsync()
   {
      var start = new Button { Content = "Discard session and start paused" };
      var note = new TextBlock { Text = "Keep this sound and start a fresh, endless performance.", TextWrapping = TextWrapping.Wrap };
      start.Click += (_, _) =>
      {
         try
         {
            Model.NewJourney(_studio);
            _preserveSession = false;
            _studioWarning = null;
            _savedBar = 0;
            _helpDialog?.Hide();
         }
         catch(Exception error) when(StorageError(error) || error is InvalidOperationException)
         {
            note.Text = "Unable to replace this session. Check local storage and audio components.";
         }
      };
      return ShowHelpAsync("New Journey", new StackPanel { Spacing = 12, Children = { note, start } });
   }



   private void UpdateStudioStatus()
   {
      if(_studioStatus is null)
      {
         return;
      }
      PlaybackInfo snapshot = Model.Snapshot;
      long remaining = Model.Minutes * 60L - (long)(snapshot.Position / Math.Max(1u, snapshot.SourceRate));
      string clock = Model.Minutes == 0 ? "Endless" : remaining <= 0 ? "Finished" :
         string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{remaining / 60}:{remaining % 60:00} left");
      string state = Model.StudioPending ? snapshot.Held != 0 ? "Pending release" : "Pending next phrase" : "Applied";
      _studioStatus.Text = _studioWarning ?? $"{clock} · {state}";
   }



   private async Task ShowStudioAsync()
   {
      var editor = new StudioEditor(Model, _studio, () => SaveJourney(force: true), UpdateStudioStatus);
      _studioStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
      UpdateStudioStatus();
      var panel = new StackPanel { Spacing = 8 };
      panel.Children.Add(_studioStatus);
      panel.Children.Add(editor.Message);
      panel.Children.Add(new ScrollViewer { Content = editor.Body, MaxHeight = Math.Clamp(PlayerRoot.ActualHeight - 290, 120, 420) });
      panel.Children.Add(editor.Actions);
      try
      {
         await ShowHelpAsync("Studio", panel);
      }
      finally
      {
         _studioStatus = null;
      }
   }
}
