/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using CommunityToolkit.Mvvm.Input;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Keep the tray commands independent of Explorer's notification icon lifetime.</summary>
internal sealed class PlayerTrayMenu
{
   /// <summary>Update transport wording as playback changes.</summary>
   private readonly MenuFlyoutItem _toggle;



   /// <summary>Reflect installation on exit in the quit action.</summary>
   private readonly MenuFlyoutItem _quit;



   /// <summary>Restore the original quit text after an offer is withdrawn.</summary>
   private readonly string _quitLabel;



   /// <summary>Expose installation actions only when available.</summary>
   private readonly MenuFlyoutItem _updates = new();



   /// <summary>Bind tray controls to the same transport as the window.</summary>
   internal PlayerTrayMenu(string title, PlayerViewModel model, Action show, Action quit)
   {
      Open = new RelayCommand(show);
      _toggle = new MenuFlyoutItem { Text = model.ActionText, Command = model.ToggleCommand };
      _quitLabel = "Quit " + title;
      _quit = new MenuFlyoutItem { Text = _quitLabel, Command = new RelayCommand(quit) };
      Flyout.Items.Add(new MenuFlyoutItem { Text = "Open " + title, Command = Open });
      Flyout.Items.Add(_toggle);
      Flyout.Items.Add(new MenuFlyoutSeparator());
      Flyout.Items.Add(_quit);
   }



   /// <summary>Reuse one flyout across tray activations.</summary>
   internal MenuFlyout Flyout { get; } = PlayerMenu.Create();



   /// <summary>Restore the full window through the shared open command.</summary>
   internal RelayCommand Open { get; }



   /// <summary>Reflect the next available action in the tray menu.</summary>
   internal void SetTransport(string action) => _toggle.Text = action;



   /// <summary>Only add the command after verifying an installed player.</summary>
   internal void EnableUpdates(MenuFlyoutItem settingsAction)
   {
      _updates.Text = settingsAction.Text;
      _updates.Command = settingsAction.Command;
      Flyout.Items.Insert(2, _updates);
   }



   /// <summary>Keep both exit choices visible while a verified download is waiting.</summary>
   internal void SetUpdateNotice(string action, bool ready)
   {
      _updates.Text = action;
      _quit.Text = ready ? _quitLabel + " and update" : _quitLabel;
   }
}
