// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import MetalKit
import SwiftUI
import UndaEclipse

struct Sky: NSViewRepresentable {
   @Environment(\.accessibilityReduceMotion) private var reduced
   let motion: Motion

   func makeNSView(context: Context) -> CanvasView {
      CanvasView(frame: .zero, device: MTLCreateSystemDefaultDevice())
   }

   func updateNSView(_ view: CanvasView, context: Context) {
      view.motion = motion
      view.reduced = reduced
      if view.window?.occlusionState.contains(.visible) == true { view.needsDisplay = true }
   }
}

final class CanvasView: MTKView {
   var motion = Motion()
   var reduced = false
   private var pipeline: MTLRenderPipelineState?
   private var commands: MTLCommandQueue?

   override init(frame: CGRect, device: MTLDevice?) {
      super.init(frame: frame, device: device)
      isPaused = true
      enableSetNeedsDisplay = true
      colorPixelFormat = .bgra8Unorm
      guard let device else { return }
      do {
         let library = try device.makeLibrary(source: Eclipse.source(), options: nil)
         let descriptor = MTLRenderPipelineDescriptor()
         descriptor.vertexFunction = library.makeFunction(name: "eclipseVertex")
         descriptor.fragmentFunction = library.makeFunction(name: "eclipseFragment")
         descriptor.colorAttachments[0].pixelFormat = colorPixelFormat
         pipeline = try device.makeRenderPipelineState(descriptor: descriptor)
         commands = device.makeCommandQueue()
      } catch {
         NSLog("Eclipse unavailable: %@", error.localizedDescription)
      }
   }

   required convenience init(coder: NSCoder) {
      self.init(frame: .zero, device: MTLCreateSystemDefaultDevice())
   }

   override func draw(_ dirtyRect: NSRect) {
      guard window?.occlusionState.contains(.visible) == true, !isHiddenOrHasHiddenAncestor,
            drawableSize.width > 0, drawableSize.height > 0,
            let pipeline, let command = commands?.makeCommandBuffer(),
            let pass = currentRenderPassDescriptor, let drawable = currentDrawable,
            let encoder = command.makeRenderCommandEncoder(descriptor: pass) else { return }
      let values = motion.uniforms(width: Float(drawableSize.width),
                                   height: Float(drawableSize.height), reduced: reduced)
      encoder.setRenderPipelineState(pipeline)
      values.withUnsafeBytes { data in
         if let base = data.baseAddress {
            encoder.setFragmentBytes(base, length: data.count, index: 0)
         }
      }
      encoder.drawPrimitives(type: .triangle, vertexStart: 0, vertexCount: 3)
      encoder.endEncoding()
      command.present(drawable)
      command.commit()
   }
}
