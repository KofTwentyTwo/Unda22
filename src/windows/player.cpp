/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "directions.hpp"
#include "route.hpp"

#include <audioclient.h>
#include <avrt.h>
#include <mmdeviceapi.h>
#include <windows.h>
#include <wrl/client.h>
#include <wrl/implements.h>

#include <chrono>
#include <cmath>
#include <memory>
#include <new>
#include <thread>

namespace
{
using Microsoft::WRL::ComPtr;
using unda::Event;
using unda::Route;



/*******************************************************************************
 ** COM resources never leave the endpoint thread. Disable notifications
 ** before releasing the observer. Each activation uses a new audio client.
 ******************************************************************************/
struct Endpoint
{
   ComPtr<IMMDeviceEnumerator> devices;
   ComPtr<Route> route;
   ComPtr<IAudioClient> client;
   ComPtr<IAudioRenderClient> render;
   Event ready;
   WAVEFORMATEX* mix = nullptr;
   UINT32 size = 0;
   bool registered = false;



   /*******************************************************************************
    ** A failed setup can leave a partially initialized endpoint.
    ******************************************************************************/
   ~Endpoint()
   {
      if(registered)
      {
         devices->UnregisterEndpointNotificationCallback(route.Get());
      }
      if(client)
      {
         client->Stop();
         render.Reset();
         client.Reset();
      }
      CoTaskMemFree(mix);
   }



   /*******************************************************************************
    ** Check the default again after subscribing to close the enumeration race.
    ******************************************************************************/
   HRESULT subscribe() noexcept
   {
      const HRESULT status = devices->RegisterEndpointNotificationCallback(route.Get());
      if(FAILED(status))
      {
         return status;
      }
      registered = true;
      ComPtr<IMMDevice> current;
      LPWSTR id = nullptr;
      HRESULT hr = devices->GetDefaultAudioEndpoint(eRender, eMultimedia, current.GetAddressOf());
      if(SUCCEEDED(hr))
      {
         hr = current->GetId(&id);
      }
      if(SUCCEEDED(hr) && wcscmp(id, route->id) != 0)
      {
         hr = AUDCLNT_E_DEVICE_INVALIDATED;
      }
      CoTaskMemFree(id);
      return hr;
   }



   /*******************************************************************************
    ** Ask the Windows audio engine for stereo float with its shared-mode
    ** rate converter. The reported mix format remains independent of the source.
    ******************************************************************************/
   HRESULT open(const unda::Playback& queue, LPCWSTR previous) noexcept
   {
      route = Microsoft::WRL::Make<Route>();
      if(!ready.handle || !route || !route->changed.handle)
      {
         return E_OUTOFMEMORY;
      }
      HRESULT hr = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL, IID_PPV_ARGS(devices.GetAddressOf()));
      ComPtr<IMMDevice> device;
      if(SUCCEEDED(hr))
      {
         hr = devices->GetDefaultAudioEndpoint(eRender, eMultimedia, device.GetAddressOf());
      }
      if(SUCCEEDED(hr))
      {
         hr = device->GetId(&route->id);
      }
      if(FAILED(hr))
      {
         return hr;
      }
      hr = unda::check_route(queue, previous, route->id);
      if(hr != S_OK)
      {
         return hr;
      }
      hr = subscribe();
      if(SUCCEEDED(hr))
      {
         hr = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr, reinterpret_cast<void**>(client.GetAddressOf()));
      }
      if(SUCCEEDED(hr))
      {
         hr = client->GetMixFormat(&mix);
      }
      if(SUCCEEDED(hr))
      {
         const DWORD flags = AUDCLNT_STREAMFLAGS_EVENTCALLBACK | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY | AUDCLNT_STREAMFLAGS_NOPERSIST;
         const WAVEFORMATEX format{WAVE_FORMAT_IEEE_FLOAT, 2, queue.rate, queue.rate * 8, 8, 32, 0};
         hr = client->Initialize(AUDCLNT_SHAREMODE_SHARED, flags, 300000, 0, &format, nullptr);
      }
      if(SUCCEEDED(hr))
      {
         hr = client->GetBufferSize(&size);
      }
      if(SUCCEEDED(hr))
      {
         hr = client->SetEventHandle(ready.handle);
      }
      if(SUCCEEDED(hr))
      {
         hr = client->GetService(IID_PPV_ARGS(render.GetAddressOf()));
      }
      return hr;
   }



   /*******************************************************************************
    ** Reserve a packet, then advance the audible clock only on release.
    ******************************************************************************/
   HRESULT submit(unda::Playback& queue) noexcept
   {
      UINT32 padding = 0;
      HRESULT hr = client->GetCurrentPadding(&padding);
      if(FAILED(hr) || padding >= size)
      {
         return hr;
      }
      const auto frames = size - padding;
      BYTE* data = nullptr;
      hr = render->GetBuffer(frames, &data);
      if(FAILED(hr))
      {
         return hr;
      }
      const auto packet = queue.prepare({reinterpret_cast<float*>(data), static_cast<size_t>(frames) * 2});
      hr = render->ReleaseBuffer(frames, 0);
      if(SUCCEEDED(hr))
      {
         queue.commit(packet);
      }
      return hr;
   }
};



/*******************************************************************************
 ** MMCSS registration is best effort. Do not change system-wide priorities.
 ******************************************************************************/
struct Priority
{
   DWORD task = 0;
   HANDLE handle = AvSetMmThreadCharacteristicsW(L"Audio", &task);



   /*******************************************************************************
    ** Restore the endpoint thread before leaving the streaming loop.
    ******************************************************************************/
   ~Priority()
   {
      if(handle)
      {
         AvRevertMmThreadCharacteristics(handle);
      }
   }
};
}



/*******************************************************************************
 ** The producer alone renders the engine. The device thread alone touches
 ** WASAPI. The UI can only post commands and read observational counters.
 ******************************************************************************/
struct unda22_player
{
   unda::Playback queue;
   unda::Directions directions;
   unda::EventHistory history;
   unda::EventHistory current_music;
   unda::EventHistory upcoming_music;
   unda::MeterHistory meter;
   unda22_engine* engine = nullptr;
   Event wake;
   Event refill;
   std::atomic<bool> closing{false};
   std::atomic<bool> active{false};
   std::atomic<uint32_t> generation{0};
   std::atomic<HRESULT> error{S_OK};
   std::atomic<uint64_t> late{0};
   std::atomic<uint32_t> rate{0};
   std::atomic<uint32_t> channels{0};
   std::atomic<uint32_t> bits{0};
   std::thread producer;
   std::thread consumer;



   std::atomic<uint64_t> tone{0x3232323232323232ULL};
   std::atomic<uint64_t> active_tone{0x3232323232323232ULL};
   std::atomic<uint64_t> revision{0};

   explicit unda22_player(uint32_t hz, uint32_t bars) noexcept : queue(hz, {bars * 2ULL * hz})
   {
      directions.source_rate = hz;
   }



   /*******************************************************************************
    ** Join while the borrowed handles and the ring are still valid.
    ******************************************************************************/
   ~unda22_player()
   {
      closing = true;
      if(wake.handle)
      {
         SetEvent(wake.handle);
      }
      if(refill.handle)
      {
         SetEvent(refill.handle);
      }
      if(consumer.joinable())
      {
         consumer.join();
      }
      if(producer.joinable())
      {
         producer.join();
      }
      unda22_destroy(&engine);
   }



   /*******************************************************************************
    ** Bound work to a two-second target. The producer never touches a device.
    ******************************************************************************/
   void produce() noexcept
   {
      using Clock = std::chrono::steady_clock;
      std::array<float, 4096> storage{};
      const uint32_t frames = 1024 * (queue.rate / UNDA22_SAMPLE_RATE);
      const auto samples = std::span{storage}.first(frames * 2ULL);
      uint64_t rendered = queue.position();
      uint64_t applied = 0;
      uint64_t audible_at = 0;
      uint64_t next_tone = active_tone.load();
      while(!closing.load())
      {
         if(queue.position() >= audible_at)
            active_tone.store(next_tone);
         if(queue.state() != UNDA22_PLAYING)
         {
            directions.acknowledge(queue.position());
            WaitForSingleObject(refill.handle, INFINITE);
            continue;
         }
         const auto submitted = queue.position();
         if(!directions.advance(submitted, engine, rendered))
         {
            error = E_FAIL;
            queue.lost();
            SetEvent(wake.handle);
            continue;
         }
         if(!unda::Directions::can_render(submitted, rendered, frames, queue.rate))
         {
            WaitForSingleObject(refill.handle, 15);
            continue;
         }
         const auto version = revision.load();
         if(applied != version)
         {
            const auto requested = tone.load();
            const auto end = queue.ending.load();
            if((version & 1) || version != revision.load())
               continue;
            unda22_studio_buffered(engine, requested, end);
            applied = version;
         }
         const auto start = Clock::now();
         const auto status = unda22_render(engine, samples.data(), samples.size(), frames);
         const auto current = unda22_active_tone(engine);
         if(current != next_tone)
         {
            next_tone = current;
            const auto bar = 2ULL * queue.rate;
            audible_at = (rendered + bar - 1) / bar * bar + 1;
         }
         const auto cue = unda22_cue(engine);
         current_music.publish(rendered + frames, static_cast<uint32_t>(cue), {queue.rate});
         upcoming_music.publish(rendered + frames, static_cast<uint32_t>(cue >> 32), {queue.rate});
         history.publish(rendered + frames, unda22_event(engine), {queue.rate});
         meter.publish(rendered, samples);
         if(status != UNDA22_OK || !queue.push(samples))
         {
            error = E_FAIL;
            queue.lost();
            SetEvent(wake.handle);
         }
         else
         {
            rendered += frames;
         }
         if(Clock::now() - start > std::chrono::microseconds(21333))
         {
            ++late;
         }
      }
   }



   /*******************************************************************************
    ** Start with silence in the endpoint, leaving the first musical packet
    ** untouched if activation fails. A route change always wins over a ready event.
    ******************************************************************************/
   HRESULT stream(Endpoint& audio, uint32_t attempt, ComPtr<Route>& approved) noexcept
   {
      BYTE* data = nullptr;
      HRESULT hr = audio.render->GetBuffer(audio.size, &data);
      if(SUCCEEDED(hr))
      {
         hr = audio.render->ReleaseBuffer(audio.size, AUDCLNT_BUFFERFLAGS_SILENT);
      }
      if(SUCCEEDED(hr))
      {
         hr = audio.client->Start();
      }
      if(FAILED(hr))
      {
         return hr;
      }
      hr = unda::check_route(queue, approved ? approved->id : nullptr, audio.route->id);
      if(hr != S_OK || attempt != generation.load())
      {
         return hr;
      }
      approved = audio.route;
      rate = audio.mix->nSamplesPerSec;
      channels = audio.mix->nChannels;
      bits = audio.mix->wBitsPerSample;
      error = S_OK;
      active = true;
      const Priority priority;
      const HANDLE events[]{audio.route->changed.handle, wake.handle, audio.ready.handle};
      while(!closing.load() && generation.load() == attempt && queue.state() != UNDA22_DEVICE_LOST)
      {
         const auto event = WaitForMultipleObjects(3, events, FALSE, 1500);
         if(event == WAIT_OBJECT_0 + 1)
         {
            continue;
         }
         if(event != WAIT_OBJECT_0 + 2)
         {
            return AUDCLNT_E_DEVICE_INVALIDATED;
         }
         if(queue.state() == UNDA22_PAUSED && queue.quiet())
         {
            SetEvent(refill.handle);
            // Let the short ramp already submitted to Windows reach the device.
            UINT32 pending = 0;
            hr = audio.client->GetCurrentPadding(&pending);
            if(FAILED(hr) || !pending)
            {
               return hr;
            }
            continue;
         }
         hr = audio.submit(queue);
         if(FAILED(hr))
         {
            return hr;
         }
      }
      return S_OK;
   }



   /*******************************************************************************
    ** Start every retry with a fresh endpoint. While disconnected wait for an
    ** intentional play command. Do not retry against an unconfirmed destination.
    ******************************************************************************/
   void consume() noexcept
   {
      const auto init = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
      ComPtr<Route> approved;
      while(!closing.load())
      {
         if(queue.state() != UNDA22_PLAYING)
         {
            WaitForSingleObject(wake.handle, INFINITE);
            continue;
         }
         if(queue.available() < 8192 * (queue.rate / UNDA22_SAMPLE_RATE))
         {
            WaitForSingleObject(wake.handle, 2);
            continue;
         }
         const auto attempt = generation.load();
         Endpoint audio;
         auto hr = FAILED(init) ? init : audio.open(queue, approved ? approved->id : nullptr);
         if(hr == S_OK)
         {
            hr = stream(audio, attempt, approved);
         }
         unda::finish_attempt(queue, error, hr);
         active = false;
      }
      approved.Reset();
      if(SUCCEEDED(init))
      {
         CoUninitialize();
      }
   }
};



extern "C"
{
/*******************************************************************************
 ** Validate the ABI and transfer ownership only after both workers start.
 ******************************************************************************/
unda22_status unda22_player_create(uint32_t version, unda22_player** destination, uint64_t seed)
{
   return unda22_player_create_rate(version, destination, seed, UNDA22_SAMPLE_RATE);
}



/*******************************************************************************
 ** Reject unsupported rates before constructing the source and its queues.
 ******************************************************************************/
unda22_status unda22_player_create_rate(uint32_t version, unda22_player** destination, uint64_t seed, uint32_t hz)
{
   return unda22_player_restore(version, destination, seed, hz, 0, nullptr, 0, 0x3232323232323232ULL);
}

unda22_status unda22_player_restore(uint32_t version, unda22_player** destination, uint64_t seed, uint32_t hz,
                                    uint32_t bars, const uint32_t* actions, size_t count, uint64_t tone)
{
   if(!destination || *destination || (hz != UNDA22_SAMPLE_RATE && hz != UNDA22_REFERENCE_RATE))
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   if(version != UNDA22_PLAYER_ABI)
   {
      return UNDA22_INCOMPATIBLE_ABI;
   }
   try
   {
      auto player = std::make_unique<unda22_player>(hz, bars);
      if(!player->wake.handle || !player->refill.handle)
      {
         return UNDA22_PLAYER_UNAVAILABLE;
      }
      const auto result = unda22_create(UNDA22_ABI_VERSION, &player->engine);
      if(result != UNDA22_OK)
      {
         return result;
      }
      if(unda22_start_rate(player->engine, seed, {hz}) != UNDA22_OK)
      {
         return UNDA22_PLAYER_UNAVAILABLE;
      }
      if(unda22_restore(player->engine, bars, actions, count, tone) != UNDA22_OK)
         return UNDA22_INVALID_ARGUMENT;
      player->tone = tone;
      player->active_tone = tone;
      for(size_t i = 0; i < count; ++i)
      {
         player->directions.history[i] = actions[i];
         const auto action = actions[i] & 3;
         const bool move = action == UNDA22_MOVE;
         if(move || (action == UNDA22_FLOW && player->directions.held.load()))
         {
            player->directions.origin = (actions[i] >> 2) * 2ULL * hz;
            player->directions.answering = move;
         }
         player->directions.held = action == UNDA22_HOLD;
      }
      player->directions.size = count;
      player->producer = std::thread(&unda22_player::produce, player.get());
      player->consumer = std::thread(&unda22_player::consume, player.get());
      *destination = player.release();
      return UNDA22_OK;
   }
   catch(const std::bad_alloc&)
   {
      return UNDA22_OUT_OF_MEMORY;
   }
   catch(...)
   {
      return UNDA22_PLAYER_UNAVAILABLE;
   }
}



/*******************************************************************************
 ** A transition from device loss to play is explicit and wakes the consumer.
 ******************************************************************************/
unda22_status unda22_player_play(unda22_player* player, uint32_t play)
{
   if(!player || play > 1)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   if(play)
   {
      player->error = S_OK;
      player->queue.play();
      SetEvent(player->refill.handle);
   }
   else
   {
      player->queue.pause();
   }
   SetEvent(player->wake.handle);
   return UNDA22_OK;
}



/*******************************************************************************
 ** A queued media Play cannot clear a loss or authorize a new destination.
 ******************************************************************************/
unda22_status unda22_player_resume(unda22_player* player)
{
   if(!player)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   if(player->queue.resume())
   {
      SetEvent(player->refill.handle);
      SetEvent(player->wake.handle);
   }
   return UNDA22_OK;
}



/*******************************************************************************
 ** Reject nonfinite and out-of-range values before updating the ramp.
 ******************************************************************************/
unda22_status unda22_player_volume(unda22_player* player, float gain)
{
   if(!player || !std::isfinite(gain) || gain < 0 || gain > 1)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   player->queue.volume(gain);
   return UNDA22_OK;
}



/*******************************************************************************
 ** Invalidate pending work even when resume follows immediately.
 ******************************************************************************/
unda22_status unda22_player_interrupt(unda22_player* player)
{
   if(!player)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   player->queue.lost();
   ++player->generation;
   SetEvent(player->wake.handle);
   return UNDA22_OK;
}



/*******************************************************************************
 ** The controller never touches the planner or waits on the producer.
 ******************************************************************************/
unda22_status unda22_player_direct(unda22_player* player, uint32_t action)
{
   if(!player || action < UNDA22_HOLD || action > UNDA22_MOVE)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   player->directions.post(action);
   SetEvent(player->refill.handle);
   return UNDA22_OK;
}



/*******************************************************************************
 ** Publish source format and the active Windows mix separately.
 ******************************************************************************/
unda22_status unda22_player_query(const unda22_player* player, unda22_playback_info* output)
{
   if(!player || !output)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   const bool active = player->active.load();
   const auto& queue = player->queue;
   const auto submitted = queue.position();
   const auto origin = player->directions.origin.load();
   const bool held = player->directions.held.load();
   const bool answering = player->directions.in_answer(submitted, queue.rate);
   *output = {submitted, queue.underruns(), player->late.load(), queue.available(), queue.state(), queue.rate,
              active ? player->rate.load() : 0u, active ? player->channels.load() : 0u, active ? player->bits.load() : 0u,
              player->error.load(), active ? 1u : 0u, held ? 1u : 0u, player->directions.pending.load(), player->history.at(submitted, queue.rate), answering ? 1u : 0u, origin,
              player->current_music.at(submitted, queue.rate), player->upcoming_music.at(submitted, queue.rate)};
   return UNDA22_OK;
}



/*******************************************************************************
 ** Never expose rendered lookahead. Do not wait for the producer on a stale read.
 ******************************************************************************/
unda22_status unda22_player_samples(const unda22_player* player, uint64_t end, float* output, size_t samples)
{
   if(!player || !output || samples == 0 || samples > 16384 || samples % 2)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   const auto position = player->queue.position();
   if(end > position || position - end > 8192 || !player->meter.read(end, {output, samples}))
   {
      return UNDA22_PLAYER_UNAVAILABLE;
   }
   return UNDA22_OK;
}



/*******************************************************************************
 ** Dispose both workers and all device state in the allocating module.
 ******************************************************************************/
unda22_status unda22_player_destroy(unda22_player** owner)
{
   if(!owner)
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   delete *owner;
   *owner = nullptr;
   return UNDA22_OK;
}
}

unda22_status unda22_player_studio(unda22_player* player, uint64_t tone, uint64_t end_frame)
{
   if(!player)
      return UNDA22_INVALID_ARGUMENT;
   const auto rate = player->queue.rate;
   const auto now = player->queue.position();
   const bool recovering = player->revision.load() == 0 && player->queue.state() == UNDA22_PAUSED && !player->queue.available();
   if(end_frame && (end_frame % (60ULL * rate) || end_frame > 14400ULL * rate || end_frame <= now || (end_frame != player->queue.ending.load() && !recovering && end_frame < now + 6ULL * rate)))
   {
      return UNDA22_INVALID_ARGUMENT;
   }
   for(unsigned i = 0; i < 8; ++i)
   {
      if(((tone >> (8 * i)) & 255) > 100)
         return UNDA22_INVALID_ARGUMENT;
   }
   ++player->revision;
   player->tone = tone;
   player->queue.ending = end_frame;
   ++player->revision;
   return UNDA22_OK;
}

uint64_t unda22_player_tone(const unda22_player* player)
{
   return player ? player->active_tone.load() : 0;
}

size_t unda22_player_history(const unda22_player* player, uint32_t* actions, size_t capacity)
{
   if(!player)
      return 0;
   const auto count = player->directions.size.load();
   if(actions && count <= capacity && count <= player->directions.history.size())
   {
      std::copy_n(player->directions.history.begin(), count, actions);
   }
   return count;
}
