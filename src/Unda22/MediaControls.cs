/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Windows.Media;


namespace Unda22;

/// <summary>Publish the existing player to Windows without creating a second playback pipeline.</summary>
internal sealed class MediaControls : IDisposable
{
   /// <summary>Forward transport requests to the active session.</summary>
   private readonly PlayerViewModel _model;



   /// <summary>Deliver media events on the UI thread.</summary>
   private readonly DispatcherQueue _dispatcher;



   /// <summary>Hold the Windows transport registration during playback.</summary>
   private readonly SystemMediaTransportControls _transport;



   /// <summary>Ignore delayed media events once detached.</summary>
   private bool _disposed;



   /// <summary>Associate media input with this HWND and defer ownership until deliberate playback.</summary>
   internal MediaControls(nint window, PlayerViewModel model, DispatcherQueue dispatcher)
   {
      _model = model;
      _dispatcher = dispatcher;
      _transport = SystemMediaTransportControlsInterop.GetForWindow(window);
      _transport.IsEnabled = false;
      _transport.IsPlayEnabled = true;
      _transport.IsPauseEnabled = true;
      _transport.DisplayUpdater.Type = MediaPlaybackType.Music;
      _transport.DisplayUpdater.MusicProperties.Title = "Blue Hour";
      _transport.DisplayUpdater.MusicProperties.Artist = "Unda22";
      _transport.DisplayUpdater.Update();
      _transport.ButtonPressed += OnButton;
      _model.PropertyChanged += OnChanged;
   }



   /// <summary>Keep a private route interruption out of the media key handoff.</summary>
   private void OnChanged(object? sender, PropertyChangedEventArgs args)
   {
      if(args.PropertyName is nameof(PlayerViewModel.MediaKeysEnabled))
      {
         _transport.IsEnabled = _model.MediaKeysEnabled;
      }
      else if(args.PropertyName is nameof(PlayerViewModel.IsPlaying))
      {
         _transport.PlaybackStatus = _model.IsPlaying ? MediaPlaybackStatus.Playing : MediaPlaybackStatus.Paused;
      }
   }



   /// <summary>Serialize with the player buttons on the dispatcher. Never activate the editor or window.</summary>
   private void OnButton(SystemMediaTransportControls sender, SystemMediaTransportControlsButtonPressedEventArgs args)
   {
      SystemMediaTransportControlsButton button = args.Button;
      _dispatcher.TryEnqueue(() =>
      {
         if(!_disposed && button is SystemMediaTransportControlsButton.Play or SystemMediaTransportControlsButton.Pause)
         {
            ((App)Microsoft.UI.Xaml.Application.Current).Activity.Info($"Transport · Windows requested {button}.");
            _model.MediaRequest(playing: button == SystemMediaTransportControlsButton.Play);
         }
      });
   }



   /// <summary>Detach before the window relinquishes its handle.</summary>
   public void Dispose()
   {
      _disposed = true;
      _model.PropertyChanged -= OnChanged;
      _transport.ButtonPressed -= OnButton;
      _transport.IsEnabled = false;
   }
}
