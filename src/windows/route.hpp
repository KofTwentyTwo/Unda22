/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#ifndef UNDA22_ROUTE_HPP
#define UNDA22_ROUTE_HPP

#include "playback.hpp"

#include <audioclient.h>
#include <mmdeviceapi.h>
#include <windows.h>
#include <wrl/implements.h>

namespace unda
{
/*******************************************************************************
 ** Keep auto-reset events alive until their last waiter and callback exit.
 ******************************************************************************/
struct Event
{
   HANDLE handle = CreateEventW(nullptr, FALSE, FALSE, nullptr);



   /*******************************************************************************
    ** Events have a single owner.
    ******************************************************************************/
   Event() = default;
   Event(const Event&) = delete;
   Event& operator=(const Event&) = delete;



   /*******************************************************************************
    ** An invalid handle indicates failed creation and needs no cleanup.
    ******************************************************************************/
   ~Event()
   {
      if(handle)
      {
         CloseHandle(handle);
      }
   }
};



/*******************************************************************************
 ** Hold an immutable endpoint identifier for the notification lifetime.
 ** The callbacks only compare IDs and signal their own event.
 ******************************************************************************/
class Route final : public Microsoft::WRL::RuntimeClass<Microsoft::WRL::RuntimeClassFlags<Microsoft::WRL::ClassicCom>, IMMNotificationClient>
{
 public:
   Event changed;
   LPWSTR id = nullptr;



   /*******************************************************************************
    ** Release the endpoint ID on the final COM reference.
    ******************************************************************************/
   ~Route() override
   {
      CoTaskMemFree(id);
   }



   /*******************************************************************************
    ** Treat a default playback change as a loss of the approved destination.
    ******************************************************************************/
   HRESULT STDMETHODCALLTYPE OnDefaultDeviceChanged(EDataFlow flow, ERole role, LPCWSTR next) noexcept override
   {
      if(flow == eRender && role == eMultimedia && (!next || wcscmp(next, id) != 0))
      {
         SetEvent(changed.handle);
      }
      return S_OK;
   }



   /*******************************************************************************
    ** A disabled or unplugged device can disappear before the next packet.
    ******************************************************************************/
   HRESULT STDMETHODCALLTYPE OnDeviceStateChanged(LPCWSTR device, DWORD state) noexcept override
   {
      if(state != DEVICE_STATE_ACTIVE && device && wcscmp(device, id) == 0)
      {
         SetEvent(changed.handle);
      }
      return S_OK;
   }



   /*******************************************************************************
    ** A removed endpoint follows the same rule as a disabled endpoint.
    ******************************************************************************/
   HRESULT STDMETHODCALLTYPE OnDeviceRemoved(LPCWSTR device) noexcept override
   {
      return OnDeviceStateChanged(device, DEVICE_STATE_NOTPRESENT);
   }



   /*******************************************************************************
    ** Connecting a device does not consent to resuming playback.
    ******************************************************************************/
   HRESULT STDMETHODCALLTYPE OnDeviceAdded(LPCWSTR) noexcept override
   {
      return S_OK;
   }



   /*******************************************************************************
    ** A format change that invalidates the client is handled at the next write.
    ******************************************************************************/
   HRESULT STDMETHODCALLTYPE OnPropertyValueChanged(LPCWSTR, const PROPERTYKEY) noexcept override
   {
      return S_OK;
   }
};



/*******************************************************************************
 ** Compare opaque endpoint IDs before opening the stream, and again
 ** before approving it. A pause during activation cancels without a fault.
 ******************************************************************************/
inline HRESULT check_route(const Playback& queue, LPCWSTR previous, LPCWSTR candidate) noexcept
{
   const bool same = previous && candidate && wcscmp(previous, candidate) == 0;
   if(candidate && queue.accepts(same))
   {
      return S_OK;
   }
   return queue.state() == UNDA22_PLAYING ? AUDCLNT_E_DEVICE_INVALIDATED : S_FALSE;
}



/*******************************************************************************
 ** Centralize the policy for every activation, streaming and routing failure.
 ** The next attempt must come from the listener, even if Windows has a fallback.
 ******************************************************************************/
inline void finish_attempt(Playback& queue, std::atomic<HRESULT>& error, HRESULT result) noexcept
{
   queue.disconnect();
   if(FAILED(result))
   {
      error = result;
      queue.lost();
   }
}
}
#endif
