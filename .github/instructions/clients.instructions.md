---
applyTo: "**/Clients/**"
---

# Client Rules

- Handle raw HTTP communication and DTO mapping only
- Wrap generated OpenAPI client code or raw HTTP calls
- Do not hand-edit Kiota-generated client files under `Mogri/Clients/` — regenerate from `OpenApiSpecs/` instead
- Keep API communication logic separate from business logic
- Services consume Clients and translate raw Client DTOs into domain Models; Client objects and raw DTOs should never be exposed to ViewModels
