// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import MetalKit
import SwiftUI
import UndaEclipse

/// Keep the 40 Hz signal out of the settings, notes, and transport observation paths.
@MainActor @Observable
final class DisplayFeed {
   var motion = Motion()
   var levels: [Float]
   var reading = ""
   @ObservationIgnored private let instruments: Instruments
   @ObservationIgnored private var frame: UInt64 = 0
   @ObservationIgnored private var samples: [Float]

   init(rate: Int) {
      instruments = Instruments(rate: rate)
      levels = instruments.values
      samples = Array(repeating: 0, count: rate == 96000 ? 16384 : 8192)
   }

   func select(_ visual: Visual) {
      instruments.reset()
      levels = instruments.values
      reading = ""
      measure(visual, tick: true)
   }

   func update(_ state: PlaybackState, visual: Visual, tick: Bool) {
      guard frame != state.frame else { return }
      frame = state.frame
      motion = state.motion
      samples.removeFirst(state.samples.count)
      samples.append(contentsOf: state.samples)
      measure(visual, tick: tick)
   }

   private func measure(_ visual: Visual, tick: Bool) {
      guard visual == .vu || visual == .spectrum else { return }
      instruments.update(samples, frame: frame, visual: visual, reduced: NSWorkspace.shared.accessibilityDisplayShouldReduceMotion)
      levels = instruments.values
      if tick || reading.isEmpty { reading = instruments.reading }
   }
}

/// Compile the original eclipse and instruments once, even when multiple windows are open.
@MainActor final class Renderer {
   static let shared = try? Renderer()
   let commands: MTLCommandQueue
   let sky: MTLRenderPipelineState
   let meters: MTLRenderPipelineState

   private init() throws {
      guard let device = MTLCreateSystemDefaultDevice(), let queue = device.makeCommandQueue() else {
         throw CocoaError(.featureUnsupported)
      }
      commands = queue
      let library = try device.makeLibrary(source: Eclipse.source(), options: nil)
      func make(_ name: String) throws -> MTLRenderPipelineState {
         let descriptor = MTLRenderPipelineDescriptor()
         descriptor.vertexFunction = library.makeFunction(name: "eclipseVertex")
         descriptor.fragmentFunction = library.makeFunction(name: name)
         descriptor.colorAttachments[0].pixelFormat = .bgra8Unorm
         return try device.makeRenderPipelineState(descriptor: descriptor)
      }
      sky = try make("eclipseFragment")
      meters = try make("instrumentFragment")
   }
}

struct Sky: NSViewRepresentable {
   let renderer: Renderer
   let visual: Visual
   let feed: DisplayFeed
   var time: TimeInterval?
   @Environment(\.accessibilityReduceMotion) private var reduced

   func makeNSView(context: Context) -> CanvasView {
      CanvasView(frame: .zero, device: renderer.commands.device)
   }

   func updateNSView(_ view: CanvasView, context: Context) {
      view.visual = visual
      view.reduced = reduced
      view.time = time
      if visual == .sky {
         view.motion = feed.motion
      }
      else {
         view.levels = feed.levels
      }
      view.refresh()
   }
}

final class CanvasView: MTKView, MTKViewDelegate {
   var visual = Visual.sky
   var motion = Motion()
   var levels: [Float] = []
   var reduced = false
   var time: TimeInterval?

   override init(frame: CGRect, device: MTLDevice?) {
      super.init(frame: frame, device: device)
      isPaused = true
      enableSetNeedsDisplay = true
      colorPixelFormat = .bgra8Unorm
      delegate = self
   }

   required convenience init(coder: NSCoder) {
      self.init(frame: .zero, device: MTLCreateSystemDefaultDevice())
   }

   /// A paused window might first be laid out behind the splash or another window.
   override func viewDidMoveToWindow() {
      super.viewDidMoveToWindow()
      let center = NotificationCenter.default
      center.removeObserver(self, name: NSWindow.didChangeOcclusionStateNotification, object: nil)
      if let window {
         center.addObserver(self, selector: #selector(visibilityChanged(_:)), name: NSWindow.didChangeOcclusionStateNotification, object: window)
         refresh()
      }
   }

   override func viewDidUnhide() {
      super.viewDidUnhide()
      refresh()
   }

   @objc private func visibilityChanged(_ note: Notification) { refresh() }

   func refresh() {
      if window?.occlusionState.contains(.visible) == true { needsDisplay = true }
   }

   func mtkView(_ view: MTKView, drawableSizeWillChange size: CGSize) { refresh() }

   func draw(in view: MTKView) {
      guard window?.occlusionState.contains(.visible) == true, !isHiddenOrHasHiddenAncestor,
         drawableSize.width > 0, drawableSize.height > 0, visual != .off,
         let renderer = Renderer.shared, let command = renderer.commands.makeCommandBuffer(),
         let pass = currentRenderPassDescriptor, let drawable = currentDrawable,
         let encoder = command.makeRenderCommandEncoder(descriptor: pass)
      else { return }
      let width = Float(drawable.texture.width)
      let height = Float(drawable.texture.height)
      var values: [Float]
      if visual == .sky {
         encoder.setRenderPipelineState(renderer.sky)
         values = motion.uniforms(width: width, height: height, reduced: reduced)
         if let time, !reduced { values[2] = Float(time.truncatingRemainder(dividingBy: 3600)) }
      }
      else {
         encoder.setRenderPipelineState(renderer.meters)
         values = [width, height, visual == .vu ? 2 : 1] + levels
      }
      values.withUnsafeBytes { data in
         if let base = data.baseAddress { encoder.setFragmentBytes(base, length: data.count, index: 0) }
      }
      encoder.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3)
      encoder.endEncoding()
      command.present(drawable)
      command.commit()
   }
}
