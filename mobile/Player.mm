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

@interface Player : UIViewController <MTKViewDelegate, UIScrollViewDelegate>
@end

@implementation Player
{
   Audio* _audio;
   UIScrollView* _scroll;
   UIStackView* _layout;
   UIStackView* _controls;
   UIStackView* _stage;
   UIStackView* _directions;
   UIStackView* _focusModes;
   MTKView* _scene;
   UndaScene* _motion;
   id<MTLCommandQueue> _queue;
   id<MTLRenderPipelineState> _pipeline;
   UIButton* _play;
   UIButton* _stay;
   UIButton* _move;
   NSTimer* _display;
   UILabel* _status;
   BOOL _visible;
   BOOL _enabled;
   NSTimer* _pending;
   NSLayoutConstraint* _height;
   NSLayoutConstraint* _width;
}

- (UILabel*)label:(NSString*)text style:(UIFontTextStyle)style
{
   UILabel* label = [UILabel new];
   label.text = text;
   label.numberOfLines = 0;
   label.font = [UIFont preferredFontForTextStyle:style];
   label.adjustsFontForContentSizeCategory = YES;
   [_controls addArrangedSubview:label];
   return label;
}

- (UIButton*)button:(NSString*)title action:(SEL)action
{
   UIButton* button = [UIButton buttonWithType:UIButtonTypeSystem];
   button.pointerInteractionEnabled = YES;
   button.configuration = UIButtonConfiguration.tintedButtonConfiguration;
   [button setTitle:title forState:UIControlStateNormal];
   button.titleLabel.adjustsFontForContentSizeCategory = YES;
   button.titleLabel.numberOfLines = 0;
   [button.heightAnchor constraintGreaterThanOrEqualToConstant:50].active = YES;
   [button addTarget:self action:action forControlEvents:UIControlEventTouchUpInside];
   [_controls addArrangedSubview:button];
   return button;
}

- (void)viewDidLoad
{
   [super viewDidLoad];
   self.view.backgroundColor = [UIColor colorWithDynamicProvider:^UIColor*(UITraitCollection* traits) {
      return traits.userInterfaceStyle == UIUserInterfaceStyleDark ? [UIColor colorWithRed:0.035 green:0.055 blue:0.11 alpha:1] : UIColor.systemBackgroundColor;
   }];
   self.view.tintColor = UIColor.systemBlueColor;
   static Audio* session;
   static dispatch_once_t once;
   dispatch_once(&once, ^{
      session = [Audio new];
   });
   _audio = session;
   UIScrollView* scroll = [UIScrollView new];
   _scroll = scroll;
   scroll.delegate = self;
   scroll.translatesAutoresizingMaskIntoConstraints = NO;
   [self.view addSubview:scroll];
   _controls = [UIStackView new];
   _controls.axis = UILayoutConstraintAxisVertical;
   _controls.spacing = 12;
   _motion = [UndaScene new];
   _scene = [[MTKView alloc] initWithFrame:CGRectZero device:MTLCreateSystemDefaultDevice()];
   _scene.paused = YES;
   _scene.preferredFramesPerSecond = 24;
   _scene.accessibilityElementsHidden = YES;
   _scene.delegate = self;
   _scene.layer.cornerRadius = 20;
   _scene.clipsToBounds = YES;
   _queue = [_scene.device newCommandQueue];
   id<MTLLibrary> library = _scene.device ? [_motion libraryForDevice:_scene.device] : nil;
   MTLRenderPipelineDescriptor* descriptor = [MTLRenderPipelineDescriptor new];
   descriptor.vertexFunction = [library newFunctionWithName:@"eclipseVertex"];
   descriptor.fragmentFunction = [library newFunctionWithName:@"eclipseFragment"];
   descriptor.colorAttachments[0].pixelFormat = _scene.colorPixelFormat;
   if(descriptor.vertexFunction && descriptor.fragmentFunction)
   {
      _pipeline = [_scene.device newRenderPipelineStateWithDescriptor:descriptor error:nullptr];
   }
   _enabled = _pipeline && _queue;
   _stage = [[UIStackView alloc] initWithArrangedSubviews:@[_scene]];
   _stage.axis = UILayoutConstraintAxisVertical;
   _layout = [[UIStackView alloc] initWithArrangedSubviews:@[_stage, _controls]];
   _layout.alignment = UIStackViewAlignmentTop;
   _layout.translatesAutoresizingMaskIntoConstraints = NO;
   _layout.spacing = 24;
   _layout.axis = UILayoutConstraintAxisVertical;
   [scroll addSubview:_layout];
   UILayoutGuide* safe = self.view.safeAreaLayoutGuide;
   UILayoutGuide* content = scroll.contentLayoutGuide;
   _play = [self button:@"Play" action:@selector(toggle)];
   _play.configuration = UIButtonConfiguration.filledButtonConfiguration;
   [_controls removeArrangedSubview:_play];
   [self.view addSubview:_play];
   _play.translatesAutoresizingMaskIntoConstraints = NO;
   _height = [_stage.heightAnchor constraintEqualToConstant:220];
   _height.priority = UILayoutPriorityDefaultHigh;
   _width = [_stage.widthAnchor constraintEqualToConstant:320];
   [NSLayoutConstraint activateConstraints:@[
      [scroll.leadingAnchor constraintEqualToAnchor:safe.leadingAnchor],
      [scroll.trailingAnchor constraintEqualToAnchor:safe.trailingAnchor],
      [scroll.topAnchor constraintEqualToAnchor:safe.topAnchor],
      [scroll.bottomAnchor constraintEqualToAnchor:_play.topAnchor constant:-8],
      [_play.centerXAnchor constraintEqualToAnchor:safe.centerXAnchor],
      [_play.widthAnchor constraintLessThanOrEqualToConstant:420],
      [_play.widthAnchor constraintLessThanOrEqualToAnchor:safe.widthAnchor constant:-40],
      [_play.bottomAnchor constraintEqualToAnchor:safe.bottomAnchor constant:-10],
      [_layout.leadingAnchor constraintEqualToAnchor:content.leadingAnchor constant:20],
      [_layout.trailingAnchor constraintEqualToAnchor:content.trailingAnchor constant:-20],
      [_layout.topAnchor constraintEqualToAnchor:content.topAnchor constant:16],
      [_layout.bottomAnchor constraintEqualToAnchor:content.bottomAnchor constant:-20],
      [_layout.widthAnchor constraintEqualToAnchor:scroll.frameLayoutGuide.widthAnchor constant:-40]
   ]];
   [self label:@"Blue Hour" style:UIFontTextStyleLargeTitle].accessibilityTraits = UIAccessibilityTraitHeader;
   _status = [self label:@"Ready to listen offline" style:UIFontTextStyleBody];
   NSLayoutConstraint* playWidth = [_play.widthAnchor constraintEqualToAnchor:safe.widthAnchor constant:-40];
   playWidth.priority = UILayoutPriorityDefaultHigh;
   playWidth.active = YES;
   _stay = [self button:@"Stay here" action:@selector(stay)];
   _move = [self button:@"Move on" action:@selector(move)];
   _move.accessibilityHint = @"Change direction at the next musical boundary.";
   _directions = [[UIStackView alloc] initWithArrangedSubviews:@[_stay, _move]];
   _directions.distribution = UIStackViewDistributionFillEqually;
   _directions.spacing = 10;
   [_controls addArrangedSubview:_directions];
   if(ua_supports(4) && ua_supports(5))
   {
      [self label:@"Focus" style:UIFontTextStyleHeadline].accessibilityTraits = UIAccessibilityTraitHeader;
      _focusModes = [UIStackView new];
      _focusModes.spacing = 8;
      _focusModes.distribution = UIStackViewDistributionFillEqually;
      [_controls addArrangedSubview:_focusModes];
      NSArray* modes = @[@"Flow", @"Deep Focus", @"Less melody"];
      for(uint32_t action = 4; action <= 6; ++action)
      {
         if(ua_supports(action))
         {
            UIButton* button = [self button:modes[action - 4] action:@selector(focus:)];
            [_focusModes addArrangedSubview:button];
            button.tag = action;
            button.selected = action == 4;
         }
      }
   }
   __weak Player* owner = self;
   [_motion install:self stack:_controls skyView:_scene rate:_audio.rate scene:^(BOOL sky) {
      [owner showSky:sky];
   } gain:^(double value) {
      [session setGain:value];
   }];
   _audio.changed = ^(NSString* message) {
      [owner update:message];
   };
   for(NSNotificationName name in @[UISceneDidActivateNotification, UISceneWillDeactivateNotification,
                                    UIAccessibilityReduceMotionStatusDidChangeNotification, UIContentSizeCategoryDidChangeNotification])
   {
      [NSNotificationCenter.defaultCenter addObserver:self selector:@selector(activity:) name:name object:nil];
   }
   [self update:_audio.playing ? @"Playing" : _status.text];
}

- (void)viewWillLayoutSubviews
{
   [super viewWillLayoutSubviews];
   if(_scene.superview != _stage) return;
   CGRect safe = self.view.safeAreaLayoutGuide.layoutFrame;
   BOOL tablet = UIDevice.currentDevice.userInterfaceIdiom == UIUserInterfaceIdiomPad;
   BOOL large = UIContentSizeCategoryIsAccessibilityCategory(self.traitCollection.preferredContentSizeCategory);
   auto layout = mobile::layout(tablet, safe.size.width, safe.size.height - _play.bounds.size.height - 18, large);
   BOOL split = layout.split && !_stage.hidden;
   _directions.axis = layout.row ? UILayoutConstraintAxisHorizontal : UILayoutConstraintAxisVertical;
   _focusModes.axis = !large && !split && safe.size.width >= 440 ? UILayoutConstraintAxisHorizontal : UILayoutConstraintAxisVertical;
   if(!split) _width.active = NO;
   _layout.axis = split ? UILayoutConstraintAxisHorizontal : UILayoutConstraintAxisVertical;
   _layout.alignment = split ? UIStackViewAlignmentTop : UIStackViewAlignmentFill;
   _height.constant = layout.stageHeight;
   _height.active = !_stage.hidden;
   _width.constant = layout.stageWidth;
   _width.active = split;
}

- (NSArray<UIKeyCommand*>*)keyCommands
{
   if(UIDevice.currentDevice.userInterfaceIdiom != UIUserInterfaceIdiomPad) return @[];
   UIKeyCommand* play = [UIKeyCommand keyCommandWithInput:@"p" modifierFlags:UIKeyModifierCommand action:@selector(playKey:)];
   play.discoverabilityTitle = _play.currentTitle;
   if(!_audio.canDirect) return @[play];
   UIKeyCommand* stay = [UIKeyCommand keyCommandWithInput:@"h" modifierFlags:UIKeyModifierCommand | UIKeyModifierShift action:@selector(stayKey:)];
   stay.discoverabilityTitle = _stay.currentTitle;
   UIKeyCommand* move = [UIKeyCommand keyCommandWithInput:UIKeyInputRightArrow modifierFlags:UIKeyModifierCommand action:@selector(moveKey:)];
   move.discoverabilityTitle = @"Move on";
   return @[play, stay, move];
}

- (void)playKey:(UIKeyCommand*)key { [self toggle]; }
- (void)stayKey:(UIKeyCommand*)key { if(_stay.enabled) [self stay]; }
- (void)moveKey:(UIKeyCommand*)key { if(_move.enabled) [self move]; }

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

- (BOOL)sceneVisible
{
   return _visible && _enabled && _scene.window && (_scene.superview != _stage ||
      CGRectIntersectsRect([_scene convertRect:_scene.bounds toView:_scroll], _scroll.bounds));
}

- (void)scrollViewDidScroll:(UIScrollView*)scrollView
{
   [self updateDrawing];
}

- (void)viewDidLayoutSubviews
{
   [super viewDidLayoutSubviews];
   [self updateDrawing];
}

- (void)updateDrawing
{
   BOOL visible = [self sceneVisible];
   _scene.paused = ![_audio animate:visible enabled:_enabled reduced:UIAccessibilityIsReduceMotionEnabled()];
   if(visible && _scene.paused)
   {
      [_scene draw];
   }
}

- (void)refresh
{
   [_display invalidate];
   _display = nil;
   [self tick];
   if(_visible && _audio.playing)
   {
      __weak Player* owner = self;
      _display = [NSTimer scheduledTimerWithTimeInterval:0.05 repeats:YES block:^(NSTimer*) {
         [owner tick];
      }];
   }
   _scene.hidden = !_enabled;
   [self updateDrawing];
   [_pending invalidate];
   _pending = nil;
   _move.enabled = _stay.enabled = _audio.canDirect;
   if(_visible && _audio.playing && !_audio.canDirect)
   {
      __weak Player* owner = self;
      _pending = [NSTimer scheduledTimerWithTimeInterval:0.15 repeats:NO block:^(NSTimer*) {
         [owner checkBoundary];
      }];
   }
}

- (void)checkBoundary
{
   if(_audio.canDirect)
   {
      _status.text = @"Playing";
   }
   [self refresh];
}

- (void)update:(NSString*)message
{
   _status.text = message;
   [_play setTitle:_audio.interrupted ? @"Cancel resume" : (_audio.playing ? @"Pause" : @"Play") forState:UIControlStateNormal];
   [_stay setTitle:_audio.held ? @"Release" : @"Stay here" forState:UIControlStateNormal];
   if(_visible && UIAccessibilityIsVoiceOverRunning())
   {
      UIAccessibilityPostNotification(UIAccessibilityAnnouncementNotification, message);
   }
   [self refresh];
}

- (void)toggle { [_audio toggle]; }
- (void)stay { [_audio stay]; }
- (void)move { [_audio move]; }

- (void)focus:(UIButton*)sender
{
   for(UIView* view in _focusModes.arrangedSubviews)
   {
      if(view.tag >= 4 && view.tag <= 6)
      {
         ((UIButton*)view).selected = view == sender;
      }
   }
   [_audio focus:(uint32_t)sender.tag];
}

- (void)showSky:(BOOL)sky
{
   _enabled = sky && _pipeline && _queue;
   _stage.hidden = !_enabled && !_motion.metering;
   [self.view setNeedsLayout];
   [self refresh];
}

- (void)tick
{
   [_motion tick:_audio.frames cue:_audio.cue held:_audio.held message:_status.text ?: @""
           audio:[_audio monitor:_visible && _audio.playing && _motion.metering]];
}

- (void)mtkView:(MTKView*)view drawableSizeWillChange:(CGSize)size
{
   if(_visible && _enabled && view.paused)
   {
      [view draw];
   }
}

- (void)drawInMTKView:(MTKView*)view
{
   if(![self sceneVisible] || view.window.windowScene.activationState != UISceneActivationStateForegroundActive)
   {
      return;
   }
   MTLRenderPassDescriptor* pass = view.currentRenderPassDescriptor;
   id<CAMetalDrawable> drawable = view.currentDrawable;
   if(!pass || !drawable)
   {
      return;
   }
   id<MTLCommandBuffer> command = [_queue commandBuffer];
   id<MTLRenderCommandEncoder> encoder = [command renderCommandEncoderWithDescriptor:pass];
   [encoder setRenderPipelineState:_pipeline];
   [_motion bind:encoder frame:_audio.frames event:_audio.event width:(float)view.drawableSize.width
      height:(float)view.drawableSize.height reduced:UIAccessibilityIsReduceMotionEnabled()];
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
