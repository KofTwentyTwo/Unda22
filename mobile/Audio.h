/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#import <Foundation/Foundation.h>

@interface Audio : NSObject
@property(nonatomic, readonly) BOOL playing;
@property(nonatomic, readonly) BOOL held;
@property(nonatomic, readonly) BOOL interrupted;
@property(nonatomic, readonly) BOOL canDirect;
@property(nonatomic, readonly) uint64_t frames;
@property(nonatomic, readonly) uint32_t event;
@property(nonatomic, copy) void (^changed)(NSString*);
@property(nonatomic, readonly) uint64_t cue;
@property(nonatomic, readonly) uint32_t rate;
- (NSData*)monitor:(BOOL)enabled;
- (void)setGain:(double)value;
- (void)toggle;
- (void)stay;
- (void)move;
- (void)focus:(uint32_t)mode;
- (BOOL)animate:(BOOL)visible enabled:(BOOL)enabled reduced:(BOOL)reduced;
@end
