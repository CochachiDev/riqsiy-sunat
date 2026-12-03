---
name: phase-gate-verifier
description: Audita, verifica y valida cualquier cambio de código o arquitectura antes de cerrar una tarea, entregando obligatoriamente una Tabla Markdown de Auditoría y Validación con evidencia real.
---

# Gate Obligatorio de Validación Final (RIQSIY SUNAT — .NET + Next.js)

Antes de dar por finalizada cualquier tarea de desarrollo, refactorización, migración o corrección de errores, ejecuta obligatoriamente este protocolo de verificación con comandos reales en terminal (nunca asumas ni inventes resultados):

## 1. Verificaciones Obligatorias
* **Base de Datos / EF Core (PostgreSQL):** Validar esquema y confirmar migraciones aplicadas sin errores en PostgreSQL real.
* **Backend (.NET):**
  * Compilación estricta: `dotnet build RiqsiySunat.slnx` (`0` errores)
  * Pruebas unitarias/integración: `dotnet test RiqsiySunat.slnx` (`100% PASS`)
* **Frontend (Next.js / TypeScript Estricto):**
  * Chequeo de tipos: `pnpm exec tsc --noEmit`
  * Linter estricto: `pnpm exec eslint . --max-warnings 0` (o `pnpm lint`)
  * Build de producción: `pnpm build`
* **Gate de Salida en Navegador Real (Runtime Verification):**
  * Levantar `RiqsiySunat.Api` + `src/Web`, navegar con Playwright headless a las rutas creadas/modificadas, verificar `0` errores de consola (`console.error` / excepciones no capturadas) y renderizado limpio de estados vacíos.
  * Detener procesos temporales al terminar.

## 2. Formato Obligatorio de Respuesta Final
Tu respuesta final **debe cerrar obligatoriamente** con una **Tabla Markdown de Auditoría y Validación**:

| Ítem de Auditoría | Alcance / Módulo | Comando o Verificación Ejecutada | Estado (`PASS`/`FAIL`) | Evidencia / Detalle |
| :--- | :--- | :--- | :--- | :--- |
| **1. [Nombre del check]** | [Paquete/Archivo] | `[comando exacto]` | `PASS` / `FAIL` | [Resultado real obtenido] |

### Regla Crítica
* Si algún ítem resulta en `FAIL`, corrígelo y vuelve a verificar antes de responder. Nunca inventes estados `PASS` sin haber ejecutado el comando real.
