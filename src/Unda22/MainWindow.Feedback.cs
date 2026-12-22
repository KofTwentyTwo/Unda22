/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;


namespace Unda22;

/// <summary>Keep playback feedback accessible as transport state changes.</summary>
public sealed partial class MainWindow
{
   /// <summary>The failed surface is already gone, so choosing Off may have no renderer left to reset.</summary>
   private void ClearSceneFailure()
   {
      if(SceneNotice.Visibility == Visibility.Visible)
      {
         SceneNotice.Visibility = Visibility.Collapsed;
         SceneNotice.Text = string.Empty;
         Explain(VisualsButton, VisualsHelp);
      }
   }



   /// <summary>Keep display failures visible without replacing the audio status or stealing focus.</summary>
   private void ReportSceneFailure(string message)
   {
      SceneNotice.Text = message;
      SceneNotice.Visibility = Visibility.Visible;
      Explain(VisualsButton, message);
      Announce(SceneNotice);
   }



   /// <summary>Notify a listening screen reader without moving focus from the user's current control.</summary>
   private static void Announce(TextBlock region)
   {
      if(AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
      {
         AutomationPeer? peer = FrameworkElementAutomationPeer.CreatePeerForElement(region);
         peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
      }
   }
}
