/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */

#include "review.hpp"
#include <array>
#include <atomic>
#include <chrono>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <future>
#include <llama.h>
#include <memory>
#include <vector>
#ifdef _WIN32
#   include <windows.h>

#   include <bcrypt.h>
#   include <share.h>

#else
#   include <CommonCrypto/CommonDigest.h>
#endif

using namespace std::chrono_literals;
using Clock = std::chrono::steady_clock;

namespace
{
template <auto release, typename T>
auto owned(T* value)
{
   return std::unique_ptr<T, decltype(release)>(value, release);
}

struct stop
{
   std::atomic_bool cancelled{};
   Clock::time_point deadline;
   bool requested() const
   {
      return cancelled || Clock::now() >= deadline;
   }
};

bool verified(FILE* file, const stop& token)
{
   if(!file)
      return false;
   std::array<unsigned char, 32> digest{};
#ifdef _WIN32
   BCRYPT_HASH_HANDLE handle{};
   if(BCryptCreateHash(BCRYPT_SHA256_ALG_HANDLE, &handle, nullptr, 0, nullptr, 0, 0) < 0)
      return false;
   auto guard = owned<BCryptDestroyHash>(handle);
#else
   CC_SHA256_CTX hash;
   if(!CC_SHA256_Init(&hash))
      return false;
#endif
   std::vector<unsigned char> buffer(256 * 1024);
   size_t remaining = 1117320736;
   while(remaining && !token.requested())
   {
      auto n = (std::min)(remaining, buffer.size());
      if(fread(buffer.data(), 1, n, file) != n)
         return false;
#ifdef _WIN32
      if(BCryptHashData(handle, buffer.data(), static_cast<ULONG>(n), 0) < 0)
         return false;
#else
      if(!CC_SHA256_Update(&hash, buffer.data(), static_cast<CC_LONG>(n)))
         return false;
#endif
      remaining -= n;
   }
   if(remaining || fgetc(file) != EOF || ferror(file) || fseek(file, 0, SEEK_SET))
      return false;
#ifdef _WIN32
   if(BCryptFinishHash(handle, digest.data(), 32, 0) < 0)
      return false;
#else
   if(!CC_SHA256_Final(digest.data(), &hash))
      return false;
#endif
   constexpr char hex[] = "0123456789abcdef";
   std::string actual;
   for(auto byte : digest)
   {
      actual += hex[byte >> 4];
      actual += hex[byte & 15];
   }
   return actual == "6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e";
}

struct backend
{
   backend()
   {
      llama_log_set([](ggml_log_level, const char*, void*) {}, nullptr);
      llama_backend_init();
   }
   ~backend()
   {
      llama_backend_free();
   }
};

std::string infer(const std::filesystem::path& path, stop& token, const std::string& instruction, const std::string& grammar)
{
#ifdef _WIN32
   auto file = owned<fclose>(_wfsopen(path.c_str(), L"rb", _SH_DENYWR));
#else
   auto file = owned<fclose>(fopen(path.c_str(), "rb"));
#endif
   if(!verified(file.get(), token))
      return {};
   static backend runtime;
   auto mp = llama_model_default_params();
   mp.n_gpu_layers = 0;
   mp.progress_callback = [](float, void* data)
   { return !static_cast<stop*>(data)->requested(); };
   mp.progress_callback_user_data = &token;
   auto model = owned<llama_model_free>(llama_model_load_from_file_ptr(file.get(), mp));
   if(!model || token.requested())
      return {};
   auto cp = llama_context_default_params();
   cp.n_ctx = 512;
   cp.n_batch = 384;
   cp.n_threads = cp.n_threads_batch = 2;
   cp.abort_callback = [](void* data)
   { return static_cast<stop*>(data)->requested(); };
   cp.abort_callback_data = &token;
   auto context = owned<llama_free>(llama_init_from_model(model.get(), cp));
   if(!context)
      return {};
   auto vocab = llama_model_get_vocab(model.get());
   auto sampler = owned<llama_sampler_free>(llama_sampler_chain_init(llama_sampler_chain_default_params()));
   auto constraint = llama_sampler_init_grammar(vocab, grammar.c_str(), "root");
   if(!constraint)
      return {};
   llama_sampler_chain_add(sampler.get(), constraint);
   llama_sampler_chain_add(sampler.get(), llama_sampler_init_greedy());
   auto prompt = "<|im_start|>user\n" + instruction + "<|im_end|>\n<|im_start|>assistant\n";
   std::array<llama_token, 384> ids{};
   int count = llama_tokenize(vocab, prompt.data(), static_cast<int>(prompt.size()), ids.data(), 384, false, true);
   if(count <= 0)
      return {};
   auto batch = owned<llama_batch_ext_free>(llama_batch_ext_init(context.get()));
   if(!batch)
      return {};

   int position = 0;
   if(!token.requested())
   {
      llama_batch_ext_clear(batch.get());
      for(int j = 0; j < count; ++j)
      {
         int index = llama_batch_ext_add_token(batch.get(), 0, ids[j]);
         if(index < 0)
            return {};
         if(!llama_batch_ext_set_pos(batch.get(), index, &position))
            return {};
         ++position;
      }
      if(!llama_batch_ext_set_output_logits(batch.get(), count - 1, true))
         return {};
      if(llama_process(context.get(), LLAMA_PROCESS_TYPE_DECODE, batch.get()))
         return {};
      ids[0] = llama_sampler_sample(sampler.get(), context.get(), -1);
      if(llama_vocab_is_eog(vocab, ids[0]))
         return {};
      char piece[128];
      int n = llama_token_to_piece(vocab, ids[0], piece, sizeof(piece), 0, false);
      if(n <= 0 || n > 128)
         return {};
      return std::string(piece, n);
   }
   return {};
}

struct reply
{
   int status;
   unda_review review{};
};
}

struct unda_ai
{
   std::filesystem::path path;
   stop token;
   uint64_t revision{};
   Clock::time_point next_note{};
   std::future<reply> work;
};

unda_ai* unda_ai_open(const char* directory)
try
{
#ifdef _WIN32
   if(!IsProcessorFeaturePresent(PF_AVX2_INSTRUCTIONS_AVAILABLE))
      return nullptr;
#endif
   if(!directory || !*directory)
      return nullptr;
   auto ai = std::make_unique<unda_ai>();
   ai->path = std::filesystem::u8path(directory) / "qwen2.5-1.5b-instruct-q4_k_m.gguf";
   if(!ai->path.is_absolute())
      return nullptr;
   return ai.release();
}
catch(...)
{
   return nullptr;
}

void unda_ai_cancel(unda_ai* ai)
{
   if(ai)
      ai->token.cancelled = true;
}

void unda_ai_close(unda_ai* ai)
{
   unda_ai_cancel(ai);
   delete ai;
}

static bool available(unda_ai* ai)
{
   if(!ai)
      return false;
   if(!ai->work.valid())
      return true;
   if(!ai->token.requested() || ai->work.wait_for(0s) != std::future_status::ready)
      return false;
   ai->work = {};
   return true;
}

int unda_ai_ask(unda_ai* ai, unda_settings current, const char* request)
try
{
   if(!ai)
      return UNDA_UNAVAILABLE;
   if(!available(ai))
      return UNDA_BUSY;
   if(!request || strnlen(request, 257) > 256)
      return UNDA_CLARIFY;
   auto candidate = studio::parse(current, request);
   if(!candidate.review.changed)
      return UNDA_CLARIFY;
   ai->revision = current.revision;
   ai->token.cancelled = false;
   ai->token.deadline = Clock::now() + 20s;
   ai->work = std::async(std::launch::async, [ai, candidate, input = std::string(request)]
                         {
      auto answer=infer(ai->path,ai->token,"Classify this music request. A means a clear Studio change, B means ambiguous. Fewer lead notes means less melody.\nRequest: "+input+
         "\nA: apply "+candidate.json+"\nB: no clear intent\nChoice:","root ::= \"A\" | \"B\"\n");
      if(answer.empty()) return reply{UNDA_UNAVAILABLE};
      if(!studio::accept(candidate,answer)) return reply{UNDA_CLARIFY};
      return reply{UNDA_REVIEW,candidate.review}; });
   return UNDA_STARTED;
}
catch(...)
{
   return UNDA_UNAVAILABLE;
}

int unda_ai_note(unda_ai* ai, uint64_t revision, int visible, const char* authored, const char* alternate)
try
{
   if(!visible || !available(ai) || Clock::now() < ai->next_note || !authored || !alternate || !*authored || !*alternate || strnlen(authored, 97) > 96 || strnlen(alternate, 97) > 96)
      return UNDA_AUTHORED;
   ai->revision = revision;
   ai->token.cancelled = false;
   ai->token.deadline = Clock::now() + 5s;
   ai->next_note = Clock::now() + 30s;
   ai->work = std::async(std::launch::async, [ai, a = std::string(authored), b = std::string(alternate)]
                         {
      auto answer=infer(ai->path,ai->token,"Choose the clearer short DJ cue. Reply A or B.\nA: "+a+"\nB: "+b,"root ::= \"A\" | \"B\"\n");
      return reply{answer=="B"?UNDA_ALTERNATE:UNDA_AUTHORED}; });
   return UNDA_AUTHORED;
}
catch(...)
{
   return UNDA_AUTHORED;
}

int unda_ai_poll(unda_ai* ai, unda_settings current, unda_review* review)
try
{
   if(!ai || !ai->work.valid())
      return UNDA_UNAVAILABLE;
   if(ai->revision != current.revision || ai->token.requested())
   {
      unda_ai_cancel(ai);
      return UNDA_UNAVAILABLE;
   }
   if(ai->work.wait_for(0s) != std::future_status::ready)
      return UNDA_BUSY;
   auto result = ai->work.get();
   if(result.status == UNDA_REVIEW)
   {
      if(!review || !studio::same(current, result.review.before))
         return UNDA_CLARIFY;
      *review = result.review;
   }
   return result.status;
}
catch(...)
{
   return UNDA_UNAVAILABLE;
}
