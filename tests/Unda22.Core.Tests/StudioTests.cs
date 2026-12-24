/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json;


namespace Unda22.Core.Tests;

public sealed class StudioTests : IDisposable
{
   private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();



   [Fact]
   public void IntentRoundTripsWithoutSeedAndProtectsFactorySounds()
   {
      var store = new StudioStore(_directory.FullName);
      Assert.Equal(8, StudioPreset.Catalog.Select(p => p.Tone.Pack()).Distinct().Count());
      Assert.Equal(0x3232323232323232UL, StudioTone.Original.Pack());
      Assert.Throws<InvalidDataException>(() => (StudioTone.Original with { Emotion = -1 }).Pack());
      Assert.Throws<InvalidDataException>(() => (StudioTone.Original with { Depth = 101 }).Pack());
      Assert.Throws<InvalidOperationException>(() => store.Store("blue hour", StudioTone.Original));
      Assert.Throws<InvalidOperationException>(() => store.Remove("Blue Hour"));
      store.Store("Night", StudioPreset.Catalog[1].Tone);
      store.Store("Copy", Assert.Single(store.Variations()).Tone);
      Assert.Throws<InvalidOperationException>(() => store.Store("COPY", StudioTone.Original, "Night"));
      store.Store("Noon", StudioTone.Original, "Night");
      store.Remove("copy");
      Assert.Equal(new StudioPreset(1, "Noon", StudioTone.Original), Assert.Single(store.Variations()));
      Assert.DoesNotContain("seed", File.ReadAllText(Path.Combine(_directory.FullName, "variations.json")), StringComparison.OrdinalIgnoreCase);
   }



   [Fact]
   public void BrokenLibraryCannotOverwriteOldData()
   {
      var store = new StudioStore(_directory.FullName);
      string path = Path.Combine(_directory.FullName, "variations.json");
      store.Store("Example", StudioTone.Original);
      string old = File.ReadAllText(path).Replace("\"version\":1", "\"version\":0", StringComparison.Ordinal);
      File.WriteAllText(path, old);
      Assert.Throws<InvalidDataException>(() => store.Store("New", StudioTone.Original));
      Assert.Equal(old, File.ReadAllText(path));
      File.WriteAllText(path, "[{}]");
      Assert.Throws<JsonException>(() => store.Variations());
   }



   [Fact]
   public void InterruptedSaveAndStaleSessionLeaveAnExplicitFreshStart()
   {
      var store = new StudioStore(_directory.FullName);
      Assert.Null(store.Resume());
      Journey original = Journey.Fresh(18) with { Bar = 4, Directions = [5, 10], Minutes = 25 };
      store.Save(original);
      string path = Path.Combine(_directory.FullName, "journey.json");
      File.WriteAllText(path + ".tmp", "{");
      Assert.Equal(original.Seed, store.Resume()!.Seed);
      Assert.Throws<InvalidDataException>(() => store.Save(original with { Directions = [5, 6] }));
      Assert.Throws<InvalidDataException>(() => store.Save(original with { Version = 2 }));
      File.WriteAllText(path, new string('a', 131073));
      Assert.Throws<InvalidDataException>(() => store.Resume());
      store.Save(Journey.Fresh(18));
      Assert.NotEqual(original.Seed, store.Resume()!.Seed);
   }



   [Theory]
   [InlineData(48000u)]
   [InlineData(96000u)]
   public void RecoveryIsSilentAndPreservesTheHeldRequestAndEnd(uint rate)
   {
      var store = new StudioStore(_directory.FullName);
      Journey session = Journey.Fresh(24) with { Bar = 29, Directions = [5], Pending = PhraseRequest.Flow, Minutes = 1, Requested = StudioPreset.Catalog[2].Tone };
      using var model = new PlayerViewModel(session, rate, null, 24);
      Assert.True(model.HasEngine);
      Assert.False(model.IsPlaying);
      Assert.False(model.MediaKeysEnabled);
      Assert.Equal(58UL * rate, model.Snapshot.Position);
      Assert.Equal(1u, model.Snapshot.Held);
      Assert.True(model.StudioPending);
      Assert.Equal(PhraseRequest.Flow, model.Checkpoint().Pending);
      Assert.Equal(session.Directions, model.Checkpoint().Directions);
      Assert.Throws<InvalidOperationException>(() => model.ApplyStudio(StudioTone.Original, 241));
      model.ApplyStudio(session.Requested, 0);
      Assert.Equal(0, model.Minutes);
      model.NewJourney(store);
      Assert.Equal(0UL, model.Snapshot.Position);
      Assert.NotEqual(session.Seed, store.Resume()!.Seed);
      Assert.Equal(session.Requested, model.Requested);
      Assert.False(model.IsPlaying);
   }



   public void Dispose() => _directory.Delete(recursive: true);
}
