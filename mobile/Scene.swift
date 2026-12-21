/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

import Foundation
import Metal
import UndaEclipse

/// Bind the shared eclipse motion to the last consumed audio block.
@objc(UndaScene)
@MainActor
public final class UndaScene: NSObject {
   private let deck = Deck()
   private lazy var meter = Meter(rate:deck.rate)
   private var motion = Motion()

   /// Compile the packaged Metal source on the playback device.
   @objc(libraryForDevice:)
   public func library(for device: MTLDevice) -> MTLLibrary? {
      do {
         return try device.makeLibrary(source: Eclipse.source(), options: nil)
      }
      catch {
         return nil
      }
   }

   /// Bind the shared uniforms at the fragment buffer index used by Eclipse.
   @objc(bind:frame:event:width:height:reduced:)
   public func bind(
      _ encoder: MTLRenderCommandEncoder, frame: UInt64, event: UInt32, width: Float, height: Float, reduced: Bool
   ) {
      motion.advance(frame: frame, rate: UInt32(deck.rate), event: event)
      motion.uniforms(width: width, height: height, reduced: reduced).withUnsafeBytes { bytes in
         if let base = bytes.baseAddress {
            encoder.setFragmentBytes(base, length: bytes.count, index: 0)
         }
      }
   }
}

import SwiftUI
import AVFAudio

private struct MobilePanel: View {
   @ObservedObject var deck: Deck
   var body: some View {
      DeckPanel(deck)
   }
}

private struct Splash: View {
   @State var shown = true
   let close: () -> Void
   var body: some View {
      LaunchPanel($shown).onChange(of:shown) { _,_ in close() }
   }
}

extension UndaScene {
   @objc public func install(_ parent: UIViewController, stack: UIStackView, skyView: UIView, rate: Int,
                             scene: @escaping (Bool)->Void, gain: @escaping (Double)->Void) {
      deck.themeChanged = { [weak parent] value in
         parent?.overrideUserInterfaceStyle = value == "Dark" ? .dark : value == "Light" ? .light : .unspecified
      }
      deck.expand = { [weak parent, weak skyView, weak deck] in
         guard let parent, let skyView, let deck else { return }
         let display = StageController()
         display.modalPresentationStyle = .overFullScreen
         display.view.backgroundColor = .black
         if deck.visual == .sky {
            guard let layout = skyView.superview as? UIStackView else { return }
            let sizing = skyView.constraints.filter { $0.firstAttribute == .height && $0.isActive }
               + layout.constraints.filter { ($0.firstItem as? UIView) === skyView && $0.firstAttribute == .width && $0.isActive }
            NSLayoutConstraint.deactivate(sizing)
            layout.removeArrangedSubview(skyView)
            display.view.addSubview(skyView)
            display.restore = {
               skyView.removeFromSuperview()
               layout.insertArrangedSubview(skyView, at:0)
               parent.view.setNeedsLayout()
            }
            display.pin(skyView)
         } else {
            let host = UIHostingController(rootView:Meters(deck))
            display.addChild(host)
            display.view.addSubview(host.view)
            display.pin(host.view)
            host.didMove(toParent:display)
         }
         display.addClose()
         parent.present(display,animated:true)
      }
      deck.rate = rate
      guard let stage = skyView.superview as? UIStackView else { return }
      let meters = UIHostingController(rootView: Meters(deck))
      parent.addChild(meters)
      meters.view.isHidden = !metering
      stage.addArrangedSubview(meters.view)
      meters.didMove(toParent: parent)
      deck.changed = { [weak meters] visual in
         meters?.view.isHidden = visual != .vu && visual != .spectrum
         scene(visual == .sky)
      }
      deck.gainChanged = gain
      scene(deck.visual == .sky)
      gain(deck.gain)
      let host = UIHostingController(rootView:MobilePanel(deck:deck))
      host.sizingOptions = .intrinsicContentSize
      host.view.backgroundColor = .clear
      parent.addChild(host)
      stack.addArrangedSubview(host.view)
      host.didMove(toParent:parent)
      if UserDefaults.standard.object(forKey:"splash") as? Bool ?? true {
         let intro = UIHostingController(rootView:Splash { [weak parent] in
            guard let screen = parent?.children.first(where: { $0 is UIHostingController<Splash> }) else { return }
            screen.willMove(toParent:nil)
            screen.view.removeFromSuperview()
            screen.removeFromParent()
         })
         parent.addChild(intro)
         intro.view.frame = parent.view.bounds
         intro.view.autoresizingMask = [.flexibleWidth,.flexibleHeight]
         parent.view.addSubview(intro.view)
         intro.didMove(toParent:parent)
      }
   }
   @objc public var metering: Bool { deck.visual == .vu || deck.visual == .spectrum }
   @objc public func tick(_ frame: UInt64, cue: UInt64, held: Bool, message: String, audio: Data?) {
      deck.output = Int(AVAudioSession.sharedInstance().sampleRate)
      deck.update(frame:frame,cue:cue,held:held,message:message)
      if let audio {
         let samples = audio.withUnsafeBytes { Array($0.bindMemory(to:Float.self)) }
         deck.levels = meter.read(samples,vu:deck.visual == .vu)
      }
   }
}

private final class StageController: UIViewController {
   var restore: (() -> Void)?
   func pin(_ scene: UIView) {
      scene.translatesAutoresizingMaskIntoConstraints = false
      NSLayoutConstraint.activate([
         scene.leadingAnchor.constraint(equalTo:view.leadingAnchor),
         scene.trailingAnchor.constraint(equalTo:view.trailingAnchor),
         scene.topAnchor.constraint(equalTo:view.topAnchor),
         scene.bottomAnchor.constraint(equalTo:view.bottomAnchor)
      ])
   }
   func addClose() {
      let close = UIButton(type:.system)
      close.configuration = .filled()
      close.setTitle("Exit full screen",for:.normal)
      close.addAction(UIAction { [weak self] _ in
         self?.dismiss(animated:true)
      },for:.touchUpInside)
      close.translatesAutoresizingMaskIntoConstraints = false
      view.addSubview(close)
      NSLayoutConstraint.activate([
         close.trailingAnchor.constraint(equalTo:view.safeAreaLayoutGuide.trailingAnchor,constant:-12),
         close.topAnchor.constraint(equalTo:view.safeAreaLayoutGuide.topAnchor,constant:12)
      ])
   }
   override func viewDidDisappear(_ animated: Bool) {
      super.viewDidDisappear(animated)
      restore?()
      restore = nil
   }
}
