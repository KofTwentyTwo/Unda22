/*
 * Copyright (c) 2026 James Maes (KofTwentyTwo)
 * SPDX-License-Identifier: MIT
 */
#define _CRT_SECURE_NO_WARNINGS
#include "render.hpp"

int main(int argc, char** argv)
{
   return argc == 5 ? run(argv) : 1;
}
