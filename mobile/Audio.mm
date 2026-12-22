/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#import "Audio.h"
#import "Buffer.hpp"
#import <AVFoundation/AVFoundation.h>
#import <MediaPlayer/MediaPlayer.h>
#import <os/log.h>

#include <memory>

@implementation Audio
{
   mobile::Transport _transport;
   std::shared_ptr<mobile::Source> _source;
   std::shared_ptr<mobile::Buffer> _buffer;
   dispatch_queue_t _worker;
   dispatch_source_t _timer;
   AVAudioEngine* _graph;
   NSArray* _tokens;
   float _gain;
   BOOL _requiresLocalPlay;
   BOOL _published;
   NSString* _route;
}

- (instancetype)init
{
   self = [super init];
   if(self)
   {
      _worker = dispatch_queue_create("com.kof22.unda22.render", DISPATCH_QUEUE_SERIAL);
      _buffer = std::make_shared<mobile::Buffer>();
      _rate = [NSUserDefaults.standardUserDefaults integerForKey:@"quality"] == 48000 ? 48000 : 96000;
      _source = std::make_shared<mobile::Source>(arc4random(), _rate);
      NSNotificationCenter* center = NSNotificationCenter.defaultCenter;
      [center addObserver:self selector:@selector(interruption:) name:AVAudioSessionInterruptionNotification object:nil];
      [center addObserver:self selector:@selector(route:) name:AVAudioSessionRouteChangeNotification object:nil];
      [center addObserver:self selector:@selector(reset:) name:AVAudioSessionMediaServicesWereResetNotification object:nil];
      [center addObserver:self selector:@selector(reset:) name:AVAudioSessionMediaServicesWereLostNotification object:nil];
      [center addObserver:self selector:@selector(configuration:) name:AVAudioEngineConfigurationChangeNotification object:nil];
      MPRemoteCommandCenter* remote = MPRemoteCommandCenter.sharedCommandCenter;
      __weak Audio* owner = self;
      NSMutableArray* tokens = [NSMutableArray array];
      for(MPRemoteCommand* command in @[remote.playCommand, remote.pauseCommand, remote.togglePlayPauseCommand])
      {
         id token = [command addTargetWithHandler:^MPRemoteCommandHandlerStatus(MPRemoteCommandEvent* event) {
            __block BOOL success = NO;
            void (^perform)(void) = ^{
               Audio* player = owner;
               if(player)
               {
                  if(event.command == remote.pauseCommand || (event.command == remote.togglePlayPauseCommand && (player.playing || player.interrupted)))
                  {
                     [player pause];
                     success = YES;
                  }
                  else
                  {
                     success = !player->_requiresLocalPlay && [player play];
                  }
               }
            };
            if(NSThread.isMainThread)
            {
               perform();
            }
            else
            {
               dispatch_sync(dispatch_get_main_queue(), perform);
            }
            return success ? MPRemoteCommandHandlerStatusSuccess : MPRemoteCommandHandlerStatusCommandFailed;
         }];
         [tokens addObject:@[command, token]];
      }
      _tokens = tokens;
   }
   return self;
}

- (void)dealloc
{
   [NSNotificationCenter.defaultCenter removeObserver:self];
   for(NSArray* entry in _tokens)
   {
      [(MPRemoteCommand*)entry[0] removeTarget:entry[1]];
   }
   [self stopGraph];
}

- (BOOL)playing { return _transport.playing; }
- (BOOL)interrupted { return _transport.interrupted; }
- (BOOL)canResume { return _transport.resume; }
- (uint32_t)underruns { return _buffer->underruns.load(); }
- (uint64_t)frames { return _buffer->consumed(); }
- (uint64_t)cue { return _buffer->cue.load(); }

- (void)setGain:(double)value
{
   _gain = (float)value;
   _graph.mainMixerNode.outputVolume = _gain;
}

- (NSData*)monitor:(BOOL)enabled
{
   _buffer->metering.store(enabled);
   if(!enabled) return nil;
   const size_t count = _rate == 96000 ? 8192 : 4096;
   NSMutableData* data = [NSMutableData dataWithLength:count * 2 * sizeof(float)];
   auto* samples = static_cast<float*>(data.mutableBytes);
   const auto first = (_buffer->consumed() + 8192 - count) % 8192;
   for(size_t i = 0; i < count * 2; ++i)
   {
      samples[i] = _buffer->monitor[(first * 2 + i) % 16384].load(std::memory_order_relaxed);
   }
   return data;
}

- (uint32_t)event { return _buffer->event.load(); }

- (BOOL)animate:(BOOL)visible enabled:(BOOL)enabled reduced:(BOOL)reduced
{
   return _transport.animate(visible, enabled, reduced);
}

- (void)publish:(NSString*)message
{
   if(_published)
   {
      MPNowPlayingInfoCenter.defaultCenter.nowPlayingInfo = @{
         MPMediaItemPropertyTitle: @"Blue Hour",
         MPMediaItemPropertyArtist: @"Unda22",
         MPNowPlayingInfoPropertyIsLiveStream: @YES,
         MPNowPlayingInfoPropertyPlaybackRate: @(self.playing ? 1.0 : 0.0)
      };
   }
   if(self.changed)
   {
      self.changed(message);
   }
}

- (AVAudioEngine*)makeGraph
{
   AVAudioEngine* graph = [AVAudioEngine new];
   AVAudioFormat* format = [[AVAudioFormat alloc] initStandardFormatWithSampleRate:_rate channels:2];
   auto buffer = _buffer;
   AVAudioSourceNode* node = [[AVAudioSourceNode alloc] initWithFormat:format renderBlock:^OSStatus(
      BOOL* silence, const AudioTimeStamp*, AVAudioFrameCount count, AudioBufferList* buffers) {
      if(buffers->mNumberBuffers != 2)
      {
         buffer->underruns.fetch_add(1);
         return kAudio_ParamError;
      }
      auto* left = static_cast<float*>(buffers->mBuffers[0].mData);
      auto* right = static_cast<float*>(buffers->mBuffers[1].mData);
      *silence = !buffer->consume({left, right}, count);
      return noErr;
   }];
   [graph attachNode:node];
   [graph connect:node to:graph.mainMixerNode format:format];
   graph.mainMixerNode.outputVolume = _gain;
   return graph;
}

- (void)stopGraph
{
   [_graph stop];
   if(_timer)
   {
      dispatch_source_cancel(_timer);
      _timer = nil;
      dispatch_sync(_worker, ^{});
      os_log_info(OS_LOG_DEFAULT, "Unda22 underruns %{public}u, render faults %{public}u, thermal state %{public}ld",
         _buffer->underruns.load(), _source->faults.load(), (long)NSProcessInfo.processInfo.thermalState);
   }
}

- (void)startWorker
{
   auto buffer = _buffer;
   auto source = _source;
   dispatch_sync(_worker, ^{ buffer->fill(*source); });
   _timer = dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER, 0, 0, _worker);
   dispatch_source_set_timer(_timer, DISPATCH_TIME_NOW, 20 * NSEC_PER_MSEC, 2 * NSEC_PER_MSEC);
   __weak Audio* owner = self;
   dispatch_source_set_event_handler(_timer, ^{
      if(!buffer->fill(*source))
      {
         dispatch_async(dispatch_get_main_queue(), ^{
            [owner pause];
            [owner publish:@"Playback stopped. Audio rendering failed."];
         });
      }
   });
   dispatch_resume(_timer);
}

- (BOOL)play
{
   if(self.playing && _graph.running)
   {
      return YES;
   }
   if(_timer)
   {
      [self stopGraph];
      _graph = nil;
   }
   if(!_transport.play())
   {
      return NO;
   }
   AVAudioSession* session = AVAudioSession.sharedInstance;
   NSError* error = nil;
   if(_source->ready() && [session setCategory:AVAudioSessionCategoryPlayback error:&error]
      && [session setActive:YES error:&error] && session.currentRoute.outputs.count)
   {
      _route = session.currentRoute.outputs.firstObject.UID;
      if(!_graph)
      {
         _graph = [self makeGraph];
      }
      [self startWorker];
      if([_graph startAndReturnError:&error])
      {
         _requiresLocalPlay = NO;
         _published = YES;
         [self publish:@"Playing"];
         return YES;
      }
   }
   _requiresLocalPlay = YES;
   [self pause];
   [self publish:@"Audio unavailable. Check the output and try Play again."];
   return NO;
}

- (void)pause
{
   _transport.pause();
   [self stopGraph];
   _graph = nil;
   if(!self.interrupted)
   {
      [AVAudioSession.sharedInstance setActive:NO withOptions:AVAudioSessionSetActiveOptionNotifyOthersOnDeactivation error:nullptr];
   }
   [self publish:@"Paused"];
}

- (void)toggle
{
   if(self.playing || self.interrupted)
   {
      [self pause];
   }
   else
   {
      [self play];
   }
}

- (void)interruption:(NSNotification*)note
{
   dispatch_async(dispatch_get_main_queue(), ^{
      NSDictionary* info = note.userInfo;
      if([info[AVAudioSessionInterruptionTypeKey] unsignedIntegerValue] == AVAudioSessionInterruptionTypeBegan)
      {
         self->_transport.begin();
         [self stopGraph];
         self->_graph = nil;
         [self publish:@"Interrupted"];
      }
      else if(self.interrupted)
      {
         BOOL allowed = ([info[AVAudioSessionInterruptionOptionKey] unsignedIntegerValue] & AVAudioSessionInterruptionOptionShouldResume) != 0;
         NSString* output = AVAudioSession.sharedInstance.currentRoute.outputs.firstObject.UID;
         if(![self->_route isEqual:output]) self->_requiresLocalPlay = YES;
         if(self->_transport.end(allowed && !self->_requiresLocalPlay))
         {
            [self play];
         }
         else
         {
            [self pause];
         }
      }
   });
}

- (void)route:(NSNotification*)note
{
   dispatch_async(dispatch_get_main_queue(), ^{
      NSUInteger reason = [note.userInfo[AVAudioSessionRouteChangeReasonKey] unsignedIntegerValue];
      NSString* output = AVAudioSession.sharedInstance.currentRoute.outputs.firstObject.UID;
      const bool lost = reason == AVAudioSessionRouteChangeReasonOldDeviceUnavailable ||
         reason == AVAudioSessionRouteChangeReasonNoSuitableRouteForCategory;
      const bool same = [self->_route isEqual:output];
      if(lost || (self->_published && !same)) self->_requiresLocalPlay = YES;
      if(self->_transport.routeLost(lost, same))
      {
         [self pause];
         [self publish:@"Output changed. Tap Play when ready."];
      }
   });
}

- (void)configuration:(NSNotification*)note
{
   dispatch_async(dispatch_get_main_queue(), ^{
      if(note.object == self->_graph && self.playing && !self->_graph.running)
      {
         self->_requiresLocalPlay = YES;
         [self pause];
         [self publish:@"Audio format changed. Tap Play to reconnect."];
      }
   });
}

- (void)reset:(NSNotification*)note
{
   dispatch_async(dispatch_get_main_queue(), ^{
      self->_requiresLocalPlay = YES;
      self->_transport = {};
      [self pause];
      [self publish:@"Audio service changed. Tap Play to reconnect."];
   });
}

// Serialize short control requests with rendering, never with the device callback.
- (uint64_t)request:(uint32_t)action
{
   if(!ua_supports(action)) return 0;
   auto source = _source;
   __block uint64_t boundary = 0;
   dispatch_sync(_worker, ^{
      if(action >= UNDA22_MODE_FLOW)
      {
         source->focus(action);
      }
      else if(!source->direct(action))
      {
         return;
      }
      boundary = source->submit();
   });
   return boundary;
}
@end
