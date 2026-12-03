---
trigger: always_on
---

# ESTÁNDARES OBLIGATORIOS DE INTERFAZ Y VALIDACIÓN — RIQSIY SUNAT

1. **Filtro UI/UX (Apple HIG):** Toda creación o modificación de interfaz en `src/Web` debe cumplir `apple-hig-ui-guard`:
   - Superficie única limpia (`#FAFAFA` / `#FFFFFF`) sin cajas anidadas redundantes.
   - `<CustomSelect />` en lugar de `<select>` nativos.
   - `<ToggleSwitch />` en lugar de checkboxes cuadrados para estados booleanos.
   - Cero jerga técnica visible al usuario final (ej. nunca mostrar stack traces, `tenant_id`, `JWT`, `HTTP 500`).
   - `tabular-nums` obligatorio en cifras monetarias, RUCs, contadores y créditos.
   - Áreas táctiles mínimas de `40px` en controles interactivos.
   - 4 estados UI obligatorios en toda vista conectada a API: `Skeleton` (carga), `Empty State` accionable, Error controlado y confirmación (`Toast` / `AlertDialog`).
2. **Prohibición Absoluta de Mocks Comerciales:** Prohibido crear `mockData.ts` o datos simulados en `src/Web` o `src/Backend`. Todo flujo debe operar contra PostgreSQL, Redis y servicios reales.
3. **Reglas de Seguridad SaaS:** Cumplir estrictamente `saas-security-rules` (cero secretos hardcodeados, CORS restrictivo, JWT <= 15 min, Refresh Token Rotation con detección de robo, RBAC con `[RequirePermission]`, Global Query Filters por `TenantId`, Bóveda AES-256-GCM).
4. **Gate de Validación Final:** Al finalizar cualquier bloque o sprint, ejecuta los checks reales (`dotnet build`, `dotnet test`, `tsc --noEmit`, `eslint --max-warnings 0`, `next build`, y verificación Runtime en navegador real) y cierra la respuesta con la **Tabla Markdown de Auditoría y Validación** (`phase-gate-verifier`).
