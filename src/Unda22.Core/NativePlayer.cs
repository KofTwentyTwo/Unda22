/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;


namespace Unda22.Core;

/// <summary>Own the native workers until their final call returns, including a cancelled activation.</summary>
internal sealed partial class NativePlayer : SafeHandleZeroOrMinusOneIsInvalid, IPlayer
{
   private const string Library = "unda22_player.dll";
   private const uint Abi = 6;



   /// <summary>Only the factory can publish a live native handle.</summary>
   internal NativePlayer() : base(ownsHandle: true)
   {
   }



   /// <summary>Create a paused performance using the version understood by this host.</summary>
   public static NativePlayer Open(ulong seed) => Open(seed, Abi);



   internal static NativePlayer OpenAtRate(ulong seed, uint rate) => Open(seed, Abi, rate);



   /// <summary>Validate compatibility before marshaling any version-dependent data.</summary>
   internal static NativePlayer Open(ulong seed, uint version, uint rate = 48000)
   {
      int status = Create(version, out nint pointer, seed, rate);
      if(status == 2)
      {
         throw new NotSupportedException("The installed audio engine requires another player version.");
      }
      RequireSuccess(status);
      var result = new NativePlayer();
      result.SetHandle(pointer);
      return result;
   }



   internal static NativePlayer Recover(Journey session, uint rate)
   {
      if(!session.Valid())
      {
         throw new InvalidDataException("Invalid checkpoint.");
      }
      RequireSuccess(Restore(Abi, out nint pointer, session.Seed, rate, session.Bar, session.Directions,
         (nuint)session.Directions.Length, session.Active.Pack()));
      var result = new NativePlayer();
      result.SetHandle(pointer);
      try
      {
         result.Configure(session.Requested, session.Minutes, rate);
         if(session.Pending != PhraseRequest.None)
         {
            result.Request(session.Pending);
         }
         return result;
      }
      catch
      {
         result.Dispose();
         throw;
      }
   }



   internal void Configure(StudioTone tone, int minutes, uint rate)
   {
      if(minutes is < 0 or > 240 || Studio(this, tone.Pack(), (ulong)minutes * 60 * rate) != 0)
      {
         throw new InvalidOperationException("Choose Endless or a total duration of 1–240 minutes with at least six seconds remaining.");
      }
   }



   internal StudioTone ActiveTone()
   {
      ulong packed = Tone(this);
      int Field(int index) => (byte)(packed >> (8 * index));
      return new StudioTone(Field(0), Field(1), Field(2), Field(3), Field(4), Field(5), Field(6), Field(7));
   }



   internal Journey Capture(Journey intent, double gain)
   {
      PlaybackInfo info = Read();
      uint bar = (uint)(info.Position / (2UL * info.SourceRate));
      uint[] entries = new uint[4096];
      nuint count = History(this, entries, (nuint)entries.Length);
      if(count > (nuint)entries.Length)
      {
         throw new InvalidDataException("Too many direction changes to resume.");
      }
      int used = (int)count;
      PhraseRequest pending = info.Pending;
      // Replay an acknowledged direction at this bar before later user edits.
      while(used > 0 && (entries[used - 1] >> 2) >= bar)
      {
         pending = (PhraseRequest)(entries[--used] & 3);
      }
      return intent with { Gain = gain, Bar = bar, Directions = entries[..used], Pending = pending, Active = ActiveTone() };
   }



   [LibraryImport(Library, EntryPoint = "unda22_player_restore")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Restore(uint version, out nint player, ulong seed, uint rate, uint bars, ReadOnlySpan<uint> actions, nuint count, ulong tone);



   [LibraryImport(Library, EntryPoint = "unda22_player_studio")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Studio(NativePlayer player, ulong tone, ulong endFrame);



   [LibraryImport(Library, EntryPoint = "unda22_player_tone")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial ulong Tone(NativePlayer player);



   [LibraryImport(Library, EntryPoint = "unda22_player_history")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial nuint History(NativePlayer player, Span<uint> actions, nuint capacity);



   /// <inheritdoc/>
   public void SetPlaying(bool playing) => RequireSuccess(Play(this, playing ? 1u : 0u));



   /// <inheritdoc/>
   public void Resume() => RequireSuccess(ResumeOutput(this));



   /// <inheritdoc/>
   public void SetVolume(float gain) => RequireSuccess(Volume(this, gain));



   /// <inheritdoc/>
   public void Interrupt() => RequireSuccess(InterruptDevice(this));



   /// <inheritdoc/>
   public void Request(PhraseRequest direction) => RequireSuccess(Direct(this, direction));



   /// <inheritdoc/>
   public PlaybackInfo Read()
   {
      RequireSuccess(Query(this, out PlaybackInfo info));
      return info;
   }



   /// <summary>Copy a bounded history of the submitted mix for the optional spectrum.</summary>
   internal bool ReadSamples(ulong position, Span<float> stereo) => Samples(this, position, stereo, (nuint)stereo.Length) == 0;



   /// <summary>The allocating DLL joins the workers and consumes the pointer.</summary>
   protected override bool ReleaseHandle() => Destroy(ref handle) == 0;



   /// <summary>Audio device faults are transport state. A rejected API call is a host error.</summary>
   private static void RequireSuccess(int status)
   {
      if(status != 0)
      {
         throw new InvalidOperationException("The local audio engine rejected the request.");
      }
   }



   /// <summary>Bind the create operation to the matching Windows player library.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_create_rate")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Create(uint version, out nint player, ulong seed, uint rate);



   /// <summary>Bind the destroy operation to the matching Windows player library.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_destroy")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Destroy(ref nint player);



   /// <summary>Bind the play operation to the matching Windows player library.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_play")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Play(NativePlayer player, uint playing);



   /// <summary>Keep a media resume conditional on the native route and transport state.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_resume")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int ResumeOutput(NativePlayer player);



   /// <summary>Bind the volume operation to the matching Windows player library.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_volume")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Volume(NativePlayer player, float gain);



   /// <summary>Bind the interrupt operation to the matching Windows player library.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_interrupt")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int InterruptDevice(NativePlayer player);



   /// <summary>Signal a change to the producer without writing musical state.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_direct")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Direct(NativePlayer player, PhraseRequest direction);



   /// <summary>No reference to managed storage survives the copy.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_samples")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Samples(NativePlayer player, ulong position, Span<float> stereo, nuint samples);



   /// <summary>Bind the query operation to the matching Windows player library.</summary>
   [LibraryImport(Library, EntryPoint = "unda22_player_query")]
   [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies)]
   private static partial int Query(NativePlayer player, out PlaybackInfo info);
}
