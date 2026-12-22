/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#import "Audio.h"
#include "Layout.hpp"
#import <MetalKit/MetalKit.h>
#import <UIKit/UIKit.h>
#include <UndaApple.h>
#import "Unda22-Swift.h"

@interface Player : UIViewController <MTKViewDelegate>
@end

@implementation Player
{
   Audio* _audio;
   UndaScene* _motion;
   __weak MTKView* _scene;
   __weak MTKView* _brand;
   id<MTLCommandQueue> _queue;
   id<MTLRenderPipelineState> _sky;
   id<MTLRenderPipelineState> _instruments;
   NSTimer* _display;
   BOOL _visible;
}

- (id<MTLRenderPipelineState>)pipeline:(NSString*)name library:(id<MTLLibrary>)library
{
   MTLRenderPipelineDescriptor* descriptor = [MTLRenderPipelineDescriptor new];
   descriptor.vertexFunction = [library newFunctionWithName:@"eclipseVertex"];
   descriptor.fragmentFunction = [library newFunctionWithName:name];
   descriptor.colorAttachments[0].pixelFormat = MTLPixelFormatBGRA8Unorm;
   if(!descriptor.vertexFunction || !descriptor.fragmentFunction) return nil;
   return [_queue.device newRenderPipelineStateWithDescriptor:descriptor error:nullptr];
}

- (MTKView*)makeView:(BOOL)brand
{
   MTKView* view = [[MTKView alloc] initWithFrame:CGRectZero device:_queue.device];
   view.paused = YES;
   view.enableSetNeedsDisplay = YES;
   view.delegate = self;
   view.accessibilityElementsHidden = YES;
   view.backgroundColor = UIColor.blackColor;
   if(brand) _brand = view;
   else _scene = view;
   return view;
}

- (void)viewDidLoad
{
   [super viewDidLoad];
   static Audio* session;
   static dispatch_once_t once;
   dispatch_once(&once, ^{
      session = [Audio new];
   });
   _audio = session;
   _motion = [UndaScene new];
   id<MTLDevice> device = MTLCreateSystemDefaultDevice();
   _queue = [device newCommandQueue];
   id<MTLLibrary> library = device ? [_motion libraryForDevice:device] : nil;
   _sky = [self pipeline:@"eclipseFragment" library:library];
   _instruments = [self pipeline:@"instrumentFragment" library:library];

   __weak Player* owner = self;
   [_motion install:self rate:_audio.rate graphics:_queue && _sky && _instruments
      makeView:^MTKView*(BOOL brand) { return [owner makeView:brand]; }
      toggle:^{ [session toggle]; }
      gain:^(double value) { [session setGain:value]; }
      request:^uint64_t(uint32_t token) { return [session request:token]; }
      refresh:^{ [owner refresh]; }];
   _audio.changed = ^(NSString* message) {
      [owner update:message];
   };
   for(NSNotificationName name in @[UISceneDidActivateNotification, UISceneWillDeactivateNotification,
                                    UIAccessibilityReduceMotionStatusDidChangeNotification, UIContentSizeCategoryDidChangeNotification])
   {
      [NSNotificationCenter.defaultCenter addObserver:self selector:@selector(activity:) name:name object:nil];
   }
   [self update:_audio.playing ? @"Playing" : @"Paused"];
}

- (void)viewDidLayoutSubviews
{
   [super viewDidLayoutSubviews];
   CGRect safe = self.view.safeAreaLayoutGuide.layoutFrame;
   BOOL tablet = self.traitCollection.userInterfaceIdiom == UIUserInterfaceIdiomPad;
   BOOL large = UIContentSizeCategoryIsAccessibilityCategory(self.traitCollection.preferredContentSizeCategory);
   auto view = mobile::layout(tablet, safe.size.width, safe.size.height, large);
   [_motion size:CGSizeMake(view.stageWidth, view.stageHeight) split:view.split row:view.row];
   [_scene setNeedsDisplay];
}

- (void)viewDidAppear:(BOOL)animated
{
   [super viewDidAppear:animated];
   _visible = self.view.window.windowScene.activationState == UISceneActivationStateForegroundActive;
   [self refresh];
}

- (void)viewWillDisappear:(BOOL)animated
{
   [super viewWillDisappear:animated];
   _visible = NO;
   [self refresh];
}

- (void)activity:(NSNotification*)note
{
   _visible = self.view.window && ![note.name isEqual:UISceneWillDeactivateNotification]
      && self.view.window.windowScene.activationState == UISceneActivationStateForegroundActive;
   [self.view setNeedsLayout];
   [self refresh];
}

- (void)refresh
{
   [_display invalidate];
   _display = nil;
   [self tick];
   [_brand setNeedsDisplay];
   [_scene setNeedsDisplay];
   if(_visible && _audio.playing)
   {
      __weak Player* owner = self;
      NSTimeInterval interval = UIAccessibilityIsReduceMotionEnabled() ? 0.25 : 0.05;
      _display = [NSTimer scheduledTimerWithTimeInterval:interval repeats:YES block:^(NSTimer*) {
         [owner tick];
      }];
   }
}

- (void)update:(NSString*)message
{
   [_motion status:message playing:_audio.playing interrupted:_audio.interrupted resume:_audio.canResume];
   [self refresh];
}

- (BOOL)visible:(MTKView*)view
{
   if((!_visible && view != _brand) || !view.window || view.hidden || view.window.windowScene.activationState != UISceneActivationStateForegroundActive) return NO;
   return CGRectIntersectsRect([view convertRect:view.bounds toView:view.window], view.window.bounds);
}

- (void)tick
{
   const BOOL visible = [self visible:_scene];
   [_motion tick:_audio.frames cue:_audio.cue underruns:_audio.underruns
           audio:[_audio monitor:visible && _audio.playing && _motion.metering]];
   if(visible && (_motion.metering || !UIAccessibilityIsReduceMotionEnabled())) [_scene setNeedsDisplay];
}

- (void)mtkView:(MTKView*)view drawableSizeWillChange:(CGSize)size
{
   [view setNeedsDisplay];
}

- (void)drawInMTKView:(MTKView*)view
{
   const BOOL brand = view == _brand;
   if((!brand && view != _scene) || ![self visible:view]) return;
   MTLRenderPassDescriptor* pass = view.currentRenderPassDescriptor;
   id<CAMetalDrawable> drawable = view.currentDrawable;
   if(!pass || !drawable) return;
   id<MTLCommandBuffer> command = [_queue commandBuffer];
   id<MTLRenderCommandEncoder> encoder = [command renderCommandEncoderWithDescriptor:pass];
   [encoder setRenderPipelineState:!brand && _motion.metering ? _instruments : _sky];
   [_motion bind:encoder brand:brand frame:_audio.frames event:_audio.event width:(float)drawable.texture.width
      height:(float)drawable.texture.height reduced:UIAccessibilityIsReduceMotionEnabled()];
   [encoder drawPrimitives:MTLPrimitiveTypeTriangle vertexStart:0 vertexCount:3];
   [encoder endEncoding];
   [command presentDrawable:drawable];
   [command commit];
}
@end

@interface PlayerWindow : UIResponder <UIWindowSceneDelegate>
@property(nonatomic, strong) UIWindow* window;
@end

@implementation PlayerWindow
- (void)scene:(UIScene*)scene willConnectToSession:(UISceneSession*)session options:(UISceneConnectionOptions*)options
{
   self.window = [[UIWindow alloc] initWithWindowScene:(UIWindowScene*)scene];
   self.window.rootViewController = [Player new];
   [self.window makeKeyAndVisible];
}
@end

@interface App : UIResponder <UIApplicationDelegate>
@end

@implementation App
@end

int main(int argc, char** argv)
{
   @autoreleasepool
   {
      return UIApplicationMain(argc, argv, nil, NSStringFromClass(App.class));
   }
}
