# ComfyUI

Mogri supports ComfyUI as a generation backend, either through a local server or Comfy Cloud. Mogri builds API-format workflows for each request and submits them to ComfyUI; it does not import arbitrary ComfyUI workflow JSON files.

This page describes the ComfyUI-specific setup, supported features, resource discovery, and known limitations. General app setup is covered in the [main README](../README.md).

## Quick Setup

1. Install ComfyUI and the model resources required by the model family you want to use.
2. For a local server, start ComfyUI with `--listen` so the phone can reach it over the local network. Use `--port` if you need a port other than the default `8188`.
3. In Mogri, open Settings, select **ComfyUI**, and enter the server URL, for example `http://192.168.1.x:8188`. Tap **Test Connection** to verify reachability without saving or replacing the active connection (Mogri probes `/api/system_stats` and falls back to `/api/object_info` if needed).
4. Use Mogri's resource refresh action after installing models, LoRAs, VAEs, text encoders, or upscalers.

For the network configuration details on the ComfyUI side, see the [ComfyUI LAN guide](https://comfyui-wiki.com/en/faq/how-to-access-comfyui-on-lan).

Mogri can also send an optional custom authentication header to a local ComfyUI server (applied to both HTTP and WebSocket connections). Comfy Cloud uses the API key configured for the Comfy Cloud backend. Connection settings, model type, and selected model preferences are stored separately per backend (ComfyUI vs Comfy Cloud), and sensitive credentials (custom auth header values and Comfy Cloud API keys) are stored in platform secure storage and isolated to their respective backend.

## Supported Workflows

Mogri generates the following ComfyUI workflows:

| Workflow | Behavior |
| --- | --- |
| Text to image | Loads the selected checkpoint or diffusion model, encodes the positive and negative prompts, samples a new latent image, decodes it, and saves the result. |
| Image to image | Uploads the source image, encodes it with the selected VAE, and uses the denoising strength during sampling. |
| Inpainting | Uploads the source image and mask, applies the mask to the encoded latent, and samples only the masked region. A configured mask blur is applied before upload. |
| Zero-denoise source | When an uploaded source image has denoising strength set to `0`, Mogri skips diffusion and saves a single direct-source image (ignoring batch count and batch size). This also applies to an inpainting request; the mask is not used because no diffusion pass occurs. |

**Batch handling:** `BatchCount` submits sequential workflow iterations over a reused WebSocket connection (reusing any uploaded source/mask images) and reports combined progress across all batches. Fixed seeds increment per batch iteration while random seeds (`-1`) generate a fresh seed per batch. `BatchSize` sets `EmptyLatentImage.batch_size` for text-to-image workflows and inserts a `RepeatLatentBatch` node for image-to-image and inpainting workflows when `BatchSize > 1`.

Normal generation requests use ComfyUI's `SaveImage` node, so generated output continues through Mogri's existing progress, cancellation, and image-download flow.

## Model Profiles

The model family selected in Mogri determines which ComfyUI loaders are used. The actual model and auxiliary resource names are discovered from the connected server.

| Model family | ComfyUI behavior |
| --- | --- |
| Stable Diffusion 1.5 and SDXL | Uses `CheckpointLoaderSimple` and the checkpoint's model, CLIP, and VAE outputs. |
| Z-Image Turbo | Uses `UNETLoader` when the model is exposed as a standalone diffusion model, a `CLIPLoader` with the `lumina2` type, a compatible VAE such as `ae.safetensors`, and model sampling Shift. Checkpoint-backed installations are also supported. |
| FLUX | Uses `UNETLoader` when appropriate, `DualCLIPLoader` with the `flux` type, `CLIPTextEncodeFlux` for the model's guidance value, a T5 text encoder, a CLIP-L text encoder, and a compatible VAE such as `ae.safetensors`. Checkpoint-backed installations are also supported. |
| Krea 2 Turbo and Krea 2 Raw | Supports checkpoint-backed models and standalone diffusion models. Uses a `CLIPLoader` with the `krea2` type, a compatible Qwen3-VL text encoder, and `qwen_image_vae.safetensors`. Krea 2 Turbo also applies model sampling Shift; Krea 2 Raw uses its model default. |

For model families that expose the Shift control in Mogri, the same user-facing value is translated to the native ComfyUI mechanism: `CLIPTextEncodeFlux.guidance` for Flux and `ModelSamplingAuraFlow.shift` for Z-Image Turbo and Krea 2 Turbo. It is kept separate from the regular CFG value sent to `KSampler`.

Model files are not included with Mogri. The selected model must be visible to the ComfyUI loader used by the generated workflow. If a model can be loaded either as a checkpoint or a standalone diffusion model, Mogri follows the resource shape reported by ComfyUI.

## Resource Discovery

When Mogri refreshes ComfyUI resources, it requests targeted per-node definitions (`/api/object_info/{node}`) in parallel to reduce payload size and memory use, automatically falling back to a single-pass streaming read of `/api/object_info` if a server (such as Comfy Cloud or an older build) returns `404`, `405`, or `501`. It populates the corresponding settings pickers from the node definitions exposed by the server:

| ComfyUI node | Resources discovered |
| --- | --- |
| `CheckpointLoaderSimple` | Checkpoint models |
| `UNETLoader` | Standalone diffusion models |
| `KSampler` | Samplers and schedulers |
| `VAELoader` | VAEs |
| `CLIPLoader` | Text encoders |
| `LoraLoader` | LoRAs |
| `UpscaleModelLoader` | Native image upscaler models |

Mogri matches persisted resource selections case-insensitively where possible and normalizes them to the exact name returned by ComfyUI before building a workflow. Refresh resources after changing ComfyUI's model paths or installing new resources.

### Model Type Detection

To automatically choose the right model profile even when filenames are opaque (for example, merged or quantized checkpoints), Mogri runs a background metadata prefetch after resource discovery finishes and performs on-demand lookups when you select a model whose metadata is not cached yet.

- For local ComfyUI servers, Mogri queries `/api/view_metadata/checkpoints?filename=...` and/or `/api/view_metadata/diffusion_models?filename=...` based on which loader(s) expose the model.
- It inspects metadata in strict priority order: authoritative spec keys (`modelspec.architecture`, `ss_base_model_version`, `base_model`, `model_type`), structured embedded ComfyUI `prompt` node inputs (`unet_name`, `ckpt_name`, `checkpoint_name`, model saver `filename_prefix`, and LoRA loader filenames), secondary metadata keys (`modelspec.title`, `merge_engine`, `ss_sd_model_name`, `modelspec.sai_model_spec`), and finally filename/path heuristics. Freeform `workflow` notes and prompt text are intentionally ignored to avoid false positives.
- Resolved model types (including `null` when a file returns `404` because it has no safetensors metadata header) are cached per server URL in `model_metadata_cache.json` with bounded concurrency (up to 6 requests) and a 5-second per-request timeout. Endpoint-level errors (`401`, `403`, `405`, `501`) short-circuit prefetching for that refresh cycle and degrade cleanly to filename detection.
- Comfy Cloud skips `/api/view_metadata/*` requests and relies on filename/path detection plus manual overrides.
- Manual overrides chosen in **Generation Settings → Advanced → Model Type** are persisted per checkpoint with an override flag so they take precedence over auto-detection, while older non-override saved defaults can self-heal when metadata or filename detection succeeds.
- **Generation Settings** displays the active model type badge next to the Model picker and shows an unverified-model hint when a model's type cannot be detected automatically (or does not match the current selection) without a manual override.

### LoRAs

Selected LoRAs are inserted into the generated workflow in the order configured in Mogri. Standard checkpoint workflows use `LoraLoader`. Model families with dedicated text encoder loaders use `LoraLoaderModelOnly` so the LoRA is applied to the model without trying to alter the separately loaded text encoder.

To filter the LoRA picker by the active model type without blocking the UI or slowing down initial connections, Mogri starts a background metadata prefetch immediately after resource discovery finishes (both on app initialization and on manual refresh). It queries `/api/view_metadata/loras?filename=...` and inspects `.safetensors` metadata keys in priority order (including `ss_base_model_version`, `modelspec.architecture`, `modelspec.sai_model_spec`, `base_model`, `model_type`, `ss_sd_model_name`, and unambiguous architecture-specific `ss_network_module` values). If metadata is absent or unrecognized, Mogri falls back to subfolder/filename hints and otherwise treats the LoRA as unknown so it remains visible for every model type.

Resolved classifications are cached both in memory and on device per server URL (`lora_metadata_cache.json`). Subsequent launches and refreshes only fetch metadata for newly added or uncached LoRAs, and entries for removed LoRAs are pruned automatically. Metadata requests run with bounded concurrency (up to 6 concurrent requests) and a 5-second per-request timeout. Per-file errors (`404`, timeouts, network errors, or malformed JSON) fall back to path/filename classification without poisoning the cache. Comfy Cloud skips `/api/view_metadata/loras` prefetching directly, and local or custom servers returning endpoint-level errors (`401`, `403`, `405`, or `501`) short-circuit remaining metadata fetches for that refresh cycle and degrade cleanly to path/filename detection while keeping unknown LoRAs visible.

`GetLorasAsync` always returns immediately with whatever metadata is currently known so LoRA pickers are never blank. When background prefetching updates any LoRA's base model, Mogri broadcasts a `LoraMetadataUpdatedMessage` via `WeakReferenceMessenger` and `LoraSelectionPage` re-filters its picker list in place without altering already-selected LoRAs.

On `LoraSelectionPage`, the picker filters available LoRAs by the currently selected model type (both Krea 2 Turbo and Krea 2 Raw match Krea 2 LoRAs, and unknown LoRAs are always shown at the end of the filtered list labeled `(Unknown)`). A **Show all LoRAs** toggle temporarily bypasses filtering, and switching model types never removes already-selected LoRAs or resets their strengths.

## Native Upscaling

ComfyUI upscaling uses the selected model's native scale. Mogri discovers upscaler models from the `UpscaleModelLoader` entry in `/api/object_info`. Install or configure models in ComfyUI's `upscale_models` resource location, then refresh backend resources in Mogri. The upscaler picker contains the names ComfyUI exposes to `UpscaleModelLoader`.

For normal text-to-image, image-to-image, and inpainting requests, Mogri adds a post-generation chain equivalent to:

```text
VAEDecode -> ImageUpscaleWithModel -> SaveImage
             ^
             UpscaleModelLoader
```

For a zero-denoise source request, the source path is equivalent to:

```text
LoadImage -> ImageUpscaleWithModel -> SaveImage
             ^
             UpscaleModelLoader
```

Mogri therefore hides the generic upscale level control for ComfyUI. Forge's Hires Fix steps do not apply, and `UpscaleLevel` and `UpscaleSteps` are not used to construct a ComfyUI workflow. The selected upscaler model determines the output scale.

If the upscaler picker is empty:

1. Refresh backend resources in Mogri.
2. Confirm that the model is installed in a ComfyUI `upscale_models` location.
3. Confirm that `UpscaleModelLoader` lists the model in `/api/object_info`.
4. Verify the server URL and the ComfyUI version/resource configuration.

Very large native-scale outputs can require substantial server memory. Mogri does not currently add an in-app warning or size limit.

## Request Lifecycle

For a local ComfyUI request, Mogri:

1. Reads resource definitions from targeted `/api/object_info/{node}` endpoints (falling back to `/api/object_info` when unsupported).
2. Uploads source images and masks in parallel through `/api/upload/image` when needed.
3. Submits the generated workflow to `/api/prompt`.
4. Listens for progress and completion through ComfyUI's WebSocket endpoint (skipping unused binary preview frames and disposing the socket cleanly afterward).
5. Downloads `SaveImage` output in parallel through `/api/view` (URL-encoding `filename`, `subfolder`, and `type`) as raw bytes and saves it to the app.

Cancellation is sent through ComfyUI's interrupt endpoint. The workflow still ends in `SaveImage`, including when native upscaling is enabled, so upscaled results use the same output-download path as other generations.

## Comfy Cloud

Comfy Cloud uses the same `ComfyUiService` workflow construction, resource handling, submission, progress, and output-download behavior as local ComfyUI, with the Comfy Cloud URL and API key supplied by the app.

Comfy Cloud resource configuration and authenticated upscaler behavior require separate end-to-end verification. This documentation does not claim that every Cloud resource configuration has been tested.

## Limitations

- ComfyUI does not expose Forge's Hires Fix workflow through Mogri. Native `ImageUpscaleWithModel` upscaling is the supported ComfyUI alternative.
- ComfyUI does not use Mogri's generic configurable 2x/4x upscale level. The selected upscaler's native scale is authoritative.
- Seamless or tiled generation is not currently advertised as a ComfyUI capability.
- Mogri relies on the standard node definitions listed above and does not configure arbitrary custom-node workflows.
- Older ComfyUI releases are not a primary support target. Mogri expects the current object-info and API shapes used by the supported node definitions.

The automated tests cover object-info parsing and workflow construction. They do not replace end-to-end validation against every ComfyUI release, model installation, or Comfy Cloud resource configuration.