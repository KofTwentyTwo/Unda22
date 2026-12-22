/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Logging;
using Microsoft.UI.Xaml.Controls;
using Unda22.Graphics;
using Windows.Graphics;
using WinRT;


namespace Unda22;

/// <summary>Bind one Direct3D worker to the measured WinUI panel and retire it on the dispatcher.</summary>
internal sealed class PanelRenderer(SwapChainPanel panel, SceneFeed feed, bool reduced, Func<RectInt32, bool> covered,
   Action failure, IActivityLog log) : IDisposable
{
   /// <summary>Use the owning dispatcher for panel operations.</summary>
   private readonly Microsoft.UI.Dispatching.DispatcherQueue _queue = panel.DispatcherQueue;



   /// <summary>Cancel the render loop when the panel stops.</summary>
   private CancellationTokenSource? _source;



   /// <summary>Coalesce size changes while the window is moving.</summary>
   private SizeInt32 _pending;



   /// <summary>Delay recreation until the latest size settles.</summary>
   private long _resizeAfter;



   /// <summary>Screen bounds used to check coverage.</summary>
   internal RectInt32 Bounds { get; private set; }



   /// <summary>A render lifetime is currently allocated.</summary>
   internal bool Active => _source is not null;



   /// <summary>Fit the last frame immediately, then allocate native-resolution buffers once resizing settles.</summary>
   internal void Start(PointInt32 origin)
   {
      double w = panel.ActualWidth;
      double h = panel.ActualHeight;
      int width = (int)Math.Round(w * panel.CompositionScaleX);
      int height = (int)Math.Round(h * panel.CompositionScaleY);
      if(width < 1 || height < 1 || !panel.IsLoaded)
      {
         Stop();
         return;
      }
      feed.FitPanel(w, h);
      var bounds = new RectInt32(origin.X, origin.Y, width, height);
      if(_source is not null && (Bounds.Width != width || Bounds.Height != height))
      {
         if(_pending.Width != width || _pending.Height != height)
         {
            _pending = new SizeInt32(width, height);
            _resizeAfter = Environment.TickCount64 + 125;
         }
         if(Environment.TickCount64 < _resizeAfter)
         {
            return;
         }
         Stop();
      }
      _pending = default;
      Bounds = bounds;
      if(_source is null)
      {
         feed.Covered = covered(bounds);
         _source = new CancellationTokenSource();
         _ = RenderAsync(_source, bounds);
      }
   }



   /// <summary>Run creation, draw and disposal on a worker. Keep errors local to this view.</summary>
   private async Task RenderAsync(CancellationTokenSource source, RectInt32 bounds)
   {
      CancellationToken token = source.Token;
      try
      {
         await Task.Run(() => BlueHour.Run(feed, bounds.Width, bounds.Height, reduced, surface => Bind(surface, token), token), token).ConfigureAwait(true);
      }
      catch(OperationCanceledException) when(token.IsCancellationRequested)
      {
         // A hide or explicit exit retired the worker.
      }
      catch(Exception error)
      {
         if(!token.IsCancellationRequested)
         {
            log.Error("Could not present the Blue Hour scene.", error);
            Stop();
            failure();
         }
      }
      finally
      {
         source.Dispose();
      }
   }



   /// <summary>Hold the worker's COM reference until XAML owns its own reference or cancels.</summary>
   private void Bind(nint surface, CancellationToken token)
   {
      var attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      if(!_queue.TryEnqueue(() =>
      {
         if(token.IsCancellationRequested)
         {
            attached.TrySetCanceled(token);
            return;
         }
         try
         {
            panel.As<ISwapChainPanelNative>().SetSwapChain(surface);
            log.Info($"Visuals · Bound Direct3D surface {Bounds.Width} × {Bounds.Height} at {panel.CompositionScaleX:P0} scale.");
            attached.SetResult();
         }
         catch(Exception error)
         {
            attached.TrySetException(error);
         }
      }))
      {
         throw new InvalidOperationException("The graphics window is no longer available.");
      }
      attached.Task.Wait(token);
   }



   /// <summary>Cancel future frames and release the presentation surface before closing.</summary>
   internal void Stop()
   {
      if(_source is not null)
      {
         _source.Cancel();
         _source = null;
         try
         {
            panel.As<ISwapChainPanelNative>().SetSwapChain(0);
         }
         catch(Exception error) when(error is System.Runtime.InteropServices.COMException or InvalidCastException)
         {
            log.Error("The presentation surface was already unavailable during exit.", error);
         }
      }
   }



   /// <summary>Stop the worker before the panel is released.</summary>
   public void Dispose() => Stop();
}
