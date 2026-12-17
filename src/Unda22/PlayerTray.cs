/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.ComponentModel;
using System.Drawing;
using CommunityToolkit.Mvvm.Input;
using H.NotifyIcon;
using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Keep one Explorer icon alive independently of the visibility of the player window.</summary>
internal sealed class PlayerTray : IDisposable
{
   private readonly PlayerViewModel _model;
   private readonly TaskbarIcon _tray;
   private readonly Icon _icon;
   private readonly MenuFlyoutItem _toggle;
   private readonly MenuFlyout _menu = new();



   /// <summary>Use the same commands as the window. Keep audio at ordinary priority while hidden.</summary>
   internal PlayerTray(PlayerViewModel model, Action<Guid> mini, Action show, Action quit, IActivityLog log)
   {
      _model = model;
      var open = new RelayCommand(show);
      _menu.Items.Add(new MenuFlyoutItem { Text = "Open " + Program.Product.DisplayName, Command = open });
      _toggle = new MenuFlyoutItem { Text = model.ActionText, Command = model.ToggleCommand };
      _menu.Items.Add(_toggle);
      _menu.Items.Add(new MenuFlyoutSeparator());
      _menu.Items.Add(new MenuFlyoutItem { Text = "Quit " + Program.Product.DisplayName, Command = new RelayCommand(quit) });
      _icon = new Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "Brand", "app.ico"), 32, 32);
      _tray = new TaskbarIcon
      {
         Icon = _icon,
         ToolTipText = Program.Product.DisplayName + " · Blue Hour",
         ContextFlyout = _menu,
         LeftClickCommand = new RelayCommand(() => mini(IconId)),
         DoubleClickCommand = open,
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



   /// <summary>Offer a check only once cache-only installation discovery succeeds.</summary>
   internal void EnableUpdates(Func<Task> check)
   {
      _menu.Items.Insert(2, new MenuFlyoutItem { Text = "Check for updates…", Command = new AsyncRelayCommand(check) });
   }



   /// <summary>Keep status and the next command current even with the window hidden.</summary>
   private void Update(object? sender, PropertyChangedEventArgs args)
   {
      if(args.PropertyName is nameof(PlayerViewModel.ActionText) or nameof(PlayerViewModel.Status))
      {
         _toggle.Text = _model.ActionText;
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
