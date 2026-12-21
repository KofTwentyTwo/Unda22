/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Numerics;
using System.Runtime.InteropServices;
using Unda22.Core;
using Vortice.Direct3D;
using Vortice.DXGI;


namespace Unda22.Graphics.Tests;

/// <summary>Read the DXGI transform applied by the production composition path, before XAML takes ownership.</summary>
public sealed class CompositionTests
{
   /// <summary>Exercise the same dimensions across rendering adapters.</summary>
   public static TheoryData<int, int, double, double> PanelSizes => new()
   {
      { 648, 280, 1, 1 },
      { 648, 280, 1.25, 1.25 },
      { 2752, 1152, 1.25, 1.25 },
      { 341, 901, 1.5, 1.5 },
      { 590, 224, 1.75, 1.75 },
      { 1920, 1080, 2, 2 },
      { 318, 191, 1.25, 1.5 },
   };



   /// <summary>Exercise the production transform even on a service host without a compositor.</summary>
   [Theory]
   [MemberData(nameof(PanelSizes))]
   public void MapsBufferToPanel(int width, int height, double scaleX, double scaleY)
   {
      var feed = new SceneFeed();
      feed.FitPanel(width, height);
      int pixelsX = (int)Math.Round(width * scaleX);
      int pixelsY = (int)Math.Round(height * scaleY);
      Matrix3x2 matrix = feed.Panel!.Transform(pixelsX, pixelsY);
      Assert.Equal(Vector2.Zero, Vector2.Transform(Vector2.Zero, matrix));
      var edge = Vector2.Transform(new Vector2(pixelsX, pixelsY), matrix);
      Assert.InRange(Math.Abs(width - edge.X), 0, 0.001f);
      Assert.InRange(Math.Abs(height - edge.Y), 0, 0.001f);
   }



   /// <summary>Verify panel sizing on the software adapter.</summary>
   [Theory]
   [Trait("Category", "Desktop")]
   [MemberData(nameof(PanelSizes))]
   public void FitsPanel(int width, int height, double scaleX, double scaleY)
      => CheckPanel(width, height, scaleX, scaleY, DriverType.Warp);



   /// <summary>Exercise the same sizing contract on the physical adapter.</summary>
   [HardwareTheory]
   [Trait("Category", "Hardware")]
   [InlineData(648, 280, 1.25)]
   [InlineData(2752, 1152, 1.25)]
   [InlineData(1080, 1920, 1.5)]
   [InlineData(1920, 1080, 2)]
   public void FitsHardwarePanel(int width, int height, double scale) => CheckPanel(width, height, scale, scale, DriverType.Hardware);



   /// <summary>Compare the rendered bounds with the requested panel size.</summary>
   private static void CheckPanel(int width, int height, double scaleX, double scaleY, DriverType driver)
   {
      var feed = new SceneFeed();
      feed.FitPanel(width, height);
      using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
      int pixelsX = (int)Math.Round(width * scaleX);
      int pixelsY = (int)Math.Round(height * scaleY);
      bool bound = false;
      BlueHour.Run(feed, pixelsX, pixelsY, false, surface =>
      {
         Marshal.AddRef(surface);
         using var chain = new IDXGISwapChain1(surface);
         using IDXGISwapChain2 composition = chain.QueryInterface<IDXGISwapChain2>();
         Matrix3x2 matrix = composition.MatrixTransform;
         Assert.Equal(Vector2.Zero, Vector2.Transform(Vector2.Zero, matrix));
         var edge = Vector2.Transform(new Vector2(chain.Description1.Width, chain.Description1.Height), matrix);
         Assert.InRange(Math.Abs(width - edge.X), 0, 0.001f);
         Assert.InRange(Math.Abs(height - edge.Y), 0, 0.001f);
         bound = true;
         stop.Cancel();
      }, driver, stop.Token);
      Assert.True(bound);
   }



   /// <summary>Check the bounds of the lit glass and both meter faces on narrow, tall and wide panels.</summary>
   [Theory]
   [InlineData(292, 90)]
   [InlineData(810, 350)]
   [InlineData(810, 542)]
   [InlineData(393, 518)]
   [InlineData(2000, 843)]
   [InlineData(3440, 1440)]
   [InlineData(840, 570)]
   [InlineData(400, 740)]
   [InlineData(1720, 720)]
   public void VisibleArtwork(int width, int height)
   {
      var frame = new SceneFrame(width, height, 0, 1, 0, 0, 0, 0, 0);
      var full = new Vector4(65535);
      byte[] spectrum = BlueHour.Capture(frame with { Meter = Vector3.UnitX, Bands = new SpectrumLevels(full, full, full, full, full, full) });
      byte[] vu = BlueHour.Capture(frame with { Meter = new Vector3(2, 0.73f, 0.81f) });
      byte[] eclipse = BlueHour.Capture(frame);
      for(int band = 0; band < 24; ++band)
      {
         int x = (int)(width * (0.067 + 0.866 * (band + 0.5) / 24));
         for(int row = 0; row < 28; ++row)
         {
            int y = height - 1 - (int)(height * (0.136 + 0.735 * (row + 0.5) / 28));
            Assert.True(spectrum[4 * (x + y * width) + 2] > 140, $"Unlit band {band} row {row}.");
         }
      }
      int[] faces = new int[2];
      for(int i = 0; i < width * height; ++i)
      {
         int x = i % width;
         int y = i / width;
         bool edge = x == 0 || x == width - 1 || y == 0 || y == height - 1;
         if(vu[i * 4 + 1] > 140)
         {
            Assert.False(edge);
            ++faces[(width < 1.28 * height ? y < height / 2 : x < width / 2) ? 0 : 1];
         }
         if(edge)
         {
            Assert.True(spectrum[4 * i + 2] < 140 && eclipse[4 * i + 1] < 200);
         }
      }
      Assert.True(faces.Min() > width * height * 0.04 && faces.Min() > faces.Max() * 0.95);
      if(Environment.GetEnvironmentVariable("UNDA22_CAPTURE_DIR") is { Length: > 0 } folder)
      {
         File.WriteAllBytes(Path.Combine(folder, FormattableString.Invariant($"vu-panel-{width}x{height}.bgra")), vu);
         File.WriteAllBytes(Path.Combine(folder, FormattableString.Invariant($"spectrum-panel-{width}x{height}.bgra")), spectrum);
      }
   }



   /// <summary>Allow paused redraws only when presentation state changes.</summary>
   [Fact]
   public void ChangePausedSceneAndResizeWithoutAnimating()
   {
      var feed = new SceneFeed();
      var pass = new ScenePass(feed, 810, 350, false);
      var info = new PlaybackInfo { Position = 22, State = PlaybackState.Paused };
      feed.Publish(info);
      Assert.True(pass.TryPresent(frame => Assert.Equal(0, frame.Meter.X)));
      feed.Publish(info, default(SpectrumLevels));
      Assert.True(pass.TryPresent(frame => Assert.Equal(1, frame.Meter.X)));
      Assert.False(pass.TryPresent(_ => Assert.Fail()));
      feed.Publish(info, needles: Vector2.One);
      Assert.True(pass.TryPresent(frame => Assert.Equal(2, frame.Meter.X)));
      feed.FitPanel(648, 280);
      Assert.True(pass.TryPresent(frame => Assert.Equal(2, frame.Meter.X)));
      feed.FitPanel(648, 280);
      Assert.False(pass.TryPresent(_ => Assert.Fail()));
      feed.Publish(info);
      Assert.True(pass.TryPresent(frame => Assert.Equal(0, frame.Meter.X)));
   }
}
