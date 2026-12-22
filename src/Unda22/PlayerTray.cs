/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.ComponentModel;
using System.Drawing;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using KofTwentyTwo.AppKit.Logging;


namespace Unda22;

/// <summary>Keep one Explorer icon alive independently of the visibility of the player window.</summary>
internal sealed class PlayerTray : IDisposable
{
   /// <summary>Share playback state with the main window.</summary>
   private readonly PlayerViewModel _model;



   /// <summary>Keep the shell registration alive while hidden.</summary>
   private readonly TaskbarIcon _tray;



   /// <summary>Own the icon handle until tray disposal.</summary>
   private readonly Icon _icon;



   /// <summary>Bind notification commands to this player.</summary>
   private readonly PlayerTrayMenu _menu;



   /// <summary>Use the same commands as the window. Keep audio at ordinary priority while hidden.</summary>
   internal PlayerTray(PlayerViewModel model, Action<Guid> mini, PlayerTrayMenu menu, IActivityLog log)
   {
      _model = model;
      _menu = menu;
      _icon = new Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", "app.ico"), 32, 32);
      _tray = new TaskbarIcon
      {
         Icon = _icon,
         ToolTipText = Program.Product.DisplayName + " · Blue Hour",
         ContextFlyout = menu.Flyout,
         LeftClickCommand = new RelayCommand(() => mini(IconId)),
         DoubleClickCommand = menu.Open,
      };
      try
      {
         _tray.ForceCreate(false);
         log.Info("Shell · Tray icon registered.");
      }
      catch(InvalidOperationException error) when(!_tray.IsCreated)
      {
         // Keep the callback alive. The provider retries when Explorer broadcasts TaskbarCreated.
         log.Error("Shell · Tray unavailable. Close will minimize to the taskbar.", error);
      }
      model.PropertyChanged += Update;
   }



   /// <summary>Use the live identifier after the tray provider registers its icon.</summary>
   private Guid IconId => _tray.TrayIcon.Id;



   /// <summary>Explorer can lose the icon before the provider receives a restart notification.</summary>
   internal bool IsAvailable => _tray.IsCreated && PlayerActivation.TrayPosition(IconId) is not null;



   /// <summary>Keep status and the next command current even with the window hidden.</summary>
   private void Update(object? sender, PropertyChangedEventArgs args)
   {
      if(args.PropertyName is nameof(PlayerViewModel.ActionText) or nameof(PlayerViewModel.Status))
      {
         _menu.SetTransport(_model.ActionText);
         _tray.ToolTipText = Program.Product.DisplayName + " · Blue Hour · " + _model.Status;
      }
   }



   /// <summary>Delete the icon and release the callback window on intentional Quit.</summary>
   public void Dispose()
   {
      _model.PropertyChanged -= Update;
      _tray.Dispose();
      _icon.Dispose();
   }
}
