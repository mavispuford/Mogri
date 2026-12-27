![Mogri Logo](Media/ReadmeImages/MogriLogo.png)

Mogri is a .NET MAUI mobile application for image generation and editing. It combines a finger-friendly mobile UI with a mix of on-device processing (masking/patching, etc.) and a user-provided remote server for heavy-duty generation tasks. While it is not a replacement for professional desktop image editors, Mogri aims to bridge that gap a bit with simple (but powerful) mobile workflows.

## Overview

> **AI Disclosure**: Mogri was started in August 2022 before I used AI tools in my workflow. I had been working professionally with C# for almost 10 years, and I wanted to work on something of my own. In 2025, I brought Copilot in to accelerate my work, and I personally review/test/maintain all the code changes in the project.

There are two main tabs in the app:

| **Generate** | **Canvas** |
| --- | --- |
| ![Generate Tab Screenshot](Media/ReadmeImages/Generate-Tab.png) | ![Canvas Tab Screenshot](Media/ReadmeImages/Canvas-Tab.png) |
- **Generate**: Your main entry point to view generation results and edit settings. Image generation can continue in the background (when backgrounded, Android will show a notification with progress).
- **Canvas**: A workspace to mask/paint on images or draw freehand sketches to use as a base for generation.

### Example Workflows

#### Sketch to Image

1. Make a sketch on the `Canvas` page
2. Send it to the `Generate` tab as paint only (no masks)
3. Describe your sketch (or rather, what you want it to be)

&nbsp;&nbsp;&nbsp; ![Doodle of a tree](Media/ReadmeImages/Doodle-Tree.png) &nbsp;&nbsp;&nbsp;&nbsp;&nbsp;&nbsp; ![Generated image of a tree](Media/ReadmeImages/Generated-Tree.png)

#### Image generation and Inpainting

1. Generate a "photo of a cat".
2. Send the image to the `Canvas` tab.
3. Mask the area above the cat and send the updated canvas image back to the `Generate` tab by choosing the Inpainting option.
4. Generate with a new prompt (e.g., "wearing a top hat"), resulting in the cat now wearing a top hat.

&nbsp;&nbsp;&nbsp; ![Cat wearing a top hat inpainting demo](Media/ReadmeImages/CatWithTopHatFastSmall.gif)

#### Touch-ups

1. In the `Canvas` tab, add a photo from your device.
2. Mask an unwanted object/blemish using the magic wand or brush tool.
3. After masking, you can approach it a few different ways:
   - Send the canvas image to the `Generate` tab, and give it a prompt (e.g. "a field of grass", "clear skin, close up"), and tap the `Create` button.
   - Use the Patch tool to fill in the masked space
   - A combination of the Patch tool *and* inpainting

> The Patch tool can be useful for filling in a space that has contrasting colors (e.g. A red fire hydrant in a field of green grass), making it easier to follow up with inpainting.

#### Text & Emoji

Add Text and Emoji to the canvas to help with generation

&nbsp; ![Text Demo](Media/ReadmeImages/TextDemo.gif) &nbsp;&nbsp; ![Emoji Demo](Media/ReadmeImages/EmojiDemo.gif)

#### Bounding Box

Use the **Bounding Box** tool on the `Canvas` tab to crop into a specific region for targeted inpainting or patching. The box supports dynamic sizing and anchor-preserving placement, and results are stitched back into the full image with configurable feathered edge blending.

#### History & Vault Mode

The **History** page archives previously generated images and lets you quickly send prompts or source images back to Canvas or Generate.

- **Vault Mode**: Double pull-down on the History grid to reveal your private vault for sensitive images.
- **Hide & Unhide**: Use multi-select to move images to the vault or restore them back to standard history.
- **Safe by Default**: Navigating away from History always closes the vault automatically.


## Getting Started

### Prerequisites

- An Android or iOS phone
  - **Android** - Just install the latest APK
  - **iOS** - Currently, sideloading is required for iOS as well (SideStore, etc.)
- A running instance of **SD Forge Neo**/**ComfyUI** or a **Comfy Cloud** API key.

### Configuration

1.  After launching Mogri, navigate to the **Settings** page.
2.  Select your backend (**SD Forge Neo**/**ComfyUI**/**Comfy Cloud**) from the dropdown.
3.  Enter your backend server URL (e.g., `http://192.168.1.x:7860`), or if using Comfy Cloud, enter your API Key.
4.  *(Optional, local servers only)* Add authentication header info, if necessary

### Supported Models

Mogri provides generation profiles for the following model families:

- Stable Diffusion 1.5
- Stable Diffusion XL
- Z-Image Turbo
- FLUX
- Krea 2 Turbo
- Krea 2 Raw

All models require a compatible checkpoint to be installed and available through the selected backend. Mogri does not provide model files. The default auxiliary resources are:

| Model family | Default backend resources |
| --- | --- |
| Stable Diffusion 1.5 / Stable Diffusion XL | Compatible checkpoint; no additional VAE or text encoder is selected by Mogri |
| Z-Image Turbo | `ae.safetensors` VAE and `Qwen3` text encoder |
| FLUX | `ae.safetensors` VAE, `t5xxl`, and `clip_l` text encoders |
| Krea 2 Turbo / Krea 2 Raw | Krea checkpoint, `Qwen2D_VAE.safetensors` (SD Forge Neo) or `qwen_image_vae.safetensors` (ComfyUI), and `qwen3vl` text encoder (often listed as `qwen3vl_4b`) |

Resource names can include backend-specific suffixes. Mogri automatically detects model families from backend metadata and filename heuristics, and you can manually override the detected type under **Generation Settings → Advanced**.

When adding LoRAs, the picker automatically filters available LoRAs by the selected model type (with unrecognized LoRAs listed at the end labeled `(Unknown)`). Use the **Show all LoRAs** toggle to temporarily bypass filtering.

### Backend Configuration

#### SD Forge Neo

For setup instructions, supported workflows, resource discovery, and Forge-specific upscaling details, see [SdForgeNeo.md](Docs/SdForgeNeo.md).

#### ComfyUI

To listen for connections on the local network in ComfyUI, [follow their official guide here](https://comfyui-wiki.com/en/faq/how-to-access-comfyui-on-lan).

For setup instructions, supported workflows, resource discovery, and native upscaling details, see [ComfyUI.md](Docs/ComfyUI.md).

## Architecture

Mogri follows the MVVM pattern with an explicit split between `ViewModels`, `Coordinators`, leaf `Services`, `Clients`, `Helpers`, and a small set of framework adapter services. `ViewModels` stay focused on bound state and commands, `Coordinators` own multi-step workflows, leaf `Services` own reusable capabilities, and adapter services isolate framework concerns such as popup, navigation, toast, haptics, page animation, and main-thread dispatch from shared logic.

Notable libraries include `.NET MAUI Community Toolkit`, `SkiaSharp` for image operations and drawing, `LiteDB`, and `Microsoft.Kiota` for generating the OpenAPI backend clients. Additionally, it leverages the `ONNX Runtime` to run on-device machine-learning models (`EdgeSAM` for image segmentation and `AOT-GAN` for patching).

For a detailed breakdown of the application structure and dependency rules, see [Architecture.md](Docs/Architecture.md).

### FAQ (or *Possibly* Asked Questions)

#### Why make this? Aren't there better image editing/generation UIs out there?

This whole thing started as a fun learning exercise for me.  Also, I've found that most of the current image generation UIs (as of early 2026) aren't mobile friendly. The Gradio-based ones tend to break as soon as you leave the browser tab, and ComfyUI has a lot of complexity that is hard to adapt to mobile form factors.

The main goal for this project was to create a finger-friendly, simplified image editing/generation workflow that also exposes *some* of the more advanced settings that users might care about *(steps, samplers, denoising strength, model, LoRAs, etc.)*.

#### But I hate AI "art". Why contribute to that software space?

I hear you. Image generation is a complicated, controversial topic. I personally don't condone creating AI "art" for commercial purposes, particularly when models are trained on artists' work without their permission. That said, I also love the technology behind it, and it **does** have other uses besides imitating art. Since the early days of image generation (VQGAN-CLIP, Craiyon), I've looked at this tech as more of a toy/tool. I love to tinker, and this is a fun visual way to do it.

Mogri doesn't provide any models and instead leaves it up to the user to figure that part out. I think if any person is serious about creating and selling AI "art", they'll gravitate toward something else in the PC space, like ComfyUI etc.

#### Can you add a feature that I want?

I'm happy to entertain feature requests if they align with the Mogri vision of simplicity and user-friendliness.

#### Can you add support for X backend?

You're welcome to submit an issue and I'll consider it. Keep in mind that I'm just trying to support the most popular backends.

#### How do I find my app version?

Tap the **Mogri logo** on the **Generate** tab to bring up the **About** page — the version is displayed near the bottom (e.g., `v1.2.3 (42)`). Tap the version text to copy it to your clipboard, then include it in any bug report or issue.

#### Why do I sometimes see faces when using the Patch tool?

That's just what `AOT-GAN`, the model used for patching, likes to do sometimes 🙃. Try playing with the shape of your masks.