# Manual de Usuario — RIQSIY SUNAT (Sprints 1 al 4)

Bienvenido al manual operativo de **RIQSIY SUNAT**, plataforma de gestión tributaria multi-empresa para estudios contables y empresas en Perú.

Este manual cubre paso a paso todos los módulos habilitados hasta el **Sprint 4**:
1. Inicio de sesión, registro del estudio contable y barra superior.
2. **Resumen operativo** (`/dashboard`).
3. **Gestión de Empresas** (`/dashboard/empresas`): registro, validación de Clave SOL y obtención automática de credenciales SIRE y CPE.
4. **Libros SIRE** (`/dashboard/sire`): consultas RCE (Compras) y RVIE (Ventas), filtros, **Guardar data (Listas)** y exportación a Excel.
5. **Comprobantes (CPE)** (`/dashboard/comprobantes`): validación masiva y **descarga masiva de XML, CDR y PDF** en paquete ZIP con caché local y control de créditos.
6. **Conversor XML a PDF** (`/dashboard/xml-pdf`): generación instantánea y personalizada de PDFs sin consumir créditos.

---

## 1. Flujo General de Trabajo (De principio a fin)

```mermaid
flowchart LR
    A["1. Crear cuenta<br/>del Estudio Contable"] --> B["2. Registrar Empresa<br/>(RUC + Clave SOL)"]
    B --> C["3. Validar SOL y<br/>Obtener SIRE / CPE"]
    C --> D["4. Consultar Libros SIRE<br/>(RCE Compras / RVIE Ventas)"]
    D --> E["5a. Exportar Excel<br/>o Validar toda la propuesta"]
    D --> F["5b. Filtrar y usar<br/>'Guardar data' (Lista)"]
    F --> G["6. Validar solo esa Lista<br/>en Comprobantes (y descargar XML/PDF)"]
```

---

## 2. Acceso al Sistema y Selección de Empresa Activa

### 2.1 Registro e Inicio de Sesión
- **Crear cuenta nueva (`/register`):** Ingresa el nombre de tu estudio contable, tus datos personales, correo y contraseña segura (mínimo 8 caracteres con mayúscula, minúscula, número y símbolo). Al crear la cuenta se asignan **1,000 créditos iniciales** de bienvenida.
- **Iniciar sesión (`/login`):** Ingresa con tu correo y contraseña. Por seguridad, tras 5 intentos fallidos consecutivos la cuenta se protege temporalmente por 15 minutos.

### 2.2 Selector de Empresa Activa (Barra Superior)
En la esquina superior derecha siempre verás el **selector de empresa activa** y tu saldo de **Créditos**.
- Al cambiar la empresa en el selector superior, las vistas de **Libros SIRE** y **Comprobantes** cambian automáticamente para mostrar los datos de la empresa seleccionada.

---

## 3. Resumen Operativo (`/dashboard`)

Muestra una vista rápida del estado de tu estudio contable:
- **Créditos disponibles** y plan actual.
- **Empresas activas** frente al total registrado.
- **Empresas con SIRE activo** y **Empresas listas para Validación CPE**.
- **Últimos movimientos de créditos** registrados en tu cuenta.

---

## 4. Gestión de Empresas (`/dashboard/empresas`)

Desde aquí administras todos los RUCs de tus clientes de forma centralizada y cifrada.

### 4.1 Registrar una nueva empresa
1. Haz clic en **+ Nueva empresa**.
2. Completa **RUC (11 dígitos)**, **Razón Social**, correo de alertas (opcional), **Usuario SOL** y **Clave SOL**.
3. Los campos de **SIRE Client ID/Secret** y **Validación CPE Client ID/Secret** son opcionales al crear la empresa: puedes dejarlos vacíos y obtenerlos automáticamente en el siguiente paso.
4. Haz clic en **Guardar empresa**. Todas las credenciales se cifran antes de almacenarse.

### 4.2 Botones de acción por empresa
| Acción | Qué hace | Cuándo usarla |
| :--- | :--- | :--- |
| **Validar SOL** | Verifica en SUNAT que el RUC, Usuario SOL y Clave SOL sean correctos, detecta si el usuario es **Primario** o **Secundario** y deja lista una sesión segura. | Al registrar una empresa o si cambiaste la Clave SOL. |
| **Obtener SIRE/CPE** | Ingresa automáticamente al portal SUNAT SOL y extrae y cifra tanto las credenciales de **SIRE** como las de **Validación CPE**. | Cuando la empresa tiene usuario SOL **Primario** con sus aplicativos creados en SUNAT. |
| **Editar (lápiz)** | Permite actualizar razón social, correo, Clave SOL o ingresar manualmente las credenciales SIRE/CPE. | Si la empresa usa usuario **Secundario** o deseas cambiar credenciales manualmente. |
| **Interruptor Activa/Inactiva** | Habilita o pausa temporalmente la empresa en tu estudio. | Para clientes pausados sin borrar su historial. |
| **Eliminar (papelera)** | Abre una confirmación para borrar la empresa y sus propuestas/listas asociadas. | Cuando ya no administras ese RUC. |

### 4.3 Significado de las etiquetas de estado
- **SOL verificada · Primario / Secundario:** Acceso comprobado con SUNAT.
- **SIRE Listo / Pendiente:** Indica si la empresa ya puede consultar propuestas RCE y RVIE.
- **CPE Listo / Pendiente:** Indica si la empresa ya puede validar comprobantes masivamente contra SUNAT.

---

## 5. Libros SIRE (`/dashboard/sire`)

Permite descargar las propuestas oficiales de **RCE (Registro de Compras)** y **RVIE (Registro de Ventas)** directamente desde SUNAT.

### 5.1 Consultar una propuesta nueva
1. Verifica que la empresa correcta esté elegida en el selector superior (debe tener **SIRE Listo**).
2. Selecciona **Libro SIRE** (`RCE · Registro de Compras` o `RVIE · Registro de Ventas`), **Año** y **Mes**.
3. Haz clic en **Consultar propuesta**.
4. Verás la barra de progreso en vivo: solicitud de ticket en SUNAT → espera de generación → descarga y carga automática de comprobantes.

### 5.2 ¿Por qué ya aparece cargada al volver a entrar? vs. ¿Para qué sirve "Guardar data"?

Esta es la diferencia clave entre ambos conceptos:

```mermaid
flowchart TD
    P["Propuesta consultada en SUNAT<br/>(Se guarda AUTOMÁTICAMENTE en tu historial)<br/>Ejemplo: RCE Compras 202611 — 500 comprobantes"]
    P -->|"Al volver a entrar al sistema"| AUTO["Aparece cargada automáticamente<br/>en el selector 'Propuestas consultadas'<br/>(no necesitas consultar a SUNAT otra vez)"]
    P -->|"Aplicas filtros en pantalla<br/>(ej. Solo Facturas 01 mayores a S/ 1,000)"| FILT["Vista filtrada en tabla<br/>Ejemplo: 12 comprobantes"]
    FILT -->|"Haces clic en 'Guardar data'"| LISTA["Lista Guardada con nombre propio<br/>Ej: 'Facturas > S/ 1,000 Nov 2026' (12 items)"]
    LISTA --> VAL["En Comprobantes: validas en SUNAT<br/>SOLO esos 12 comprobantes"]
    LISTA --> DESC["En Sprint 4: descargas XML/CDR/PDF<br/>SOLO de esos 12 comprobantes"]
```

En resumen:
- **Propuestas consultadas (automático):** Guarda el **mes completo** tal cual vino de SUNAT. Por eso, al salir y volver a entrar, siempre aparece tu última propuesta cargada sin dar clic previo ni consultar a SUNAT de nuevo.
- **Guardar data (manual, sobre lo filtrado):** Guarda un **recorte específico con nombre propio** (los comprobantes que quedaron visibles después de aplicar tus filtros de búsqueda, tipo de CPE, estado o montos). Esa **Lista guardada** aparece en la sección inferior y sirve como paquete de trabajo reutilizable en **Comprobantes** (y en la futura descarga masiva de XML/CDR/PDF).

### 5.3 Acciones disponibles sobre una propuesta
- **Filtros instantáneos:** Busca por RUC, razón social, serie o número; filtra por tipo de comprobante (`01`, `03`, `07`, `08`, `14`), por estado de validación SUNAT o por rango de montos (`Mín S/` – `Máx S/`). Los 4 indicadores superiores (Comprobantes, Base imponible, IGV e Importe total) se recalculan automáticamente según tus filtros.
- **Guardar data:** Crea una **Lista guardada** con los comprobantes actualmente visibles en la tabla filtrada.
- **Validar CPE:** Envía toda la propuesta a validación oficial contra SUNAT. Al terminar, la columna **Estado SUNAT** de cada fila se actualiza automáticamente (`Aceptado`, `Anulado`, `No existe`, etc.).
- **Exportar Excel:** Descarga un archivo `.xlsx` listo para contabilidad con encabezados formateados, montos numéricos, totales y estados de validación SUNAT.

---

## 6. Validación de Comprobantes — CPE (`/dashboard/comprobantes`)

Verifica en línea contra SUNAT si un comprobante existe, está aceptado o anulado, y consulta el estado del RUC emisor y su condición de domicilio.

```mermaid
flowchart LR
    M1["Modo 1: Individual<br/>(1 comprobante manual)"] --> JOB["Validación en línea<br/>con SUNAT (progreso en vivo)"]
    M2["Modo 2: Desde SIRE / Lista<br/>(Propuesta completa o Lista guardada)"] --> JOB
    M3["Modo 3: Desde Excel (.xlsx)<br/>(Hasta 500 filas con plantilla)"] --> JOB
    JOB --> HIST["Historial de Lotes guardados<br/>(KPIs + Tabla filtrable + Exportar Excel)"]
```

### 6.1 Los 3 modos de validación
1. **Individual:** Ingresa RUC emisor, tipo de comprobante (`01`, `03`, `04`, `07`, `08`, `R1`), serie, número, fecha de emisión y monto total, y haz clic en **Validar en SUNAT**.
2. **Desde SIRE / Lista:**
   - Elige **Propuesta SIRE consultada** (para validar un periodo completo) o **Lista guardada** (para validar un subconjunto creado previamente con **Guardar data**).
   - Haz clic en **Validar lote masivo**.
3. **Desde Excel (`.xlsx`):**
   - Haz clic en **Descargar plantilla Excel** para obtener el formato oficial (`RUC_EMISOR`, `TIPO_CPE`, `SERIE`, `NUMERO`, `FECHA_EMISION`, `MONTO`, `RAZON_SOCIAL`).
   - Llena tus filas (hasta 500 comprobantes por archivo), selecciona el archivo `.xlsx` y haz clic en **Validar Excel**.

### 6.2 Historial de lotes, filtros y exportación
- Cada validación queda guardada en **Lotes de validación recientes** para la empresa activa.
- Al seleccionar cualquier lote verás:
  - **Indicadores:** Total consultados, Aceptados/Válidos, Anulados/No existen y Errores de consulta.
  - **Filtro por resultado:** Todos, Solo aceptados, Anulados/No existen o Con error.
  - **Columnas detalladas:** Emisor, Comprobante, Fecha, Monto, **Estado CPE** (`Aceptado`, `Autorizado`, `Anulado`, `No existe`), **Estado RUC** (`Activo`, `Baja definitiva`, `Suspensión temporal`, etc.) y **Condición de Domicilio** (`Habido`, `No habido`, `No hallado`, etc.).
  - **Exportar Excel:** Descarga el reporte completo con semaforización de colores (verde para aceptados, rojo para observados/anulados).

---

## 7. Descarga Masiva XML / CDR / PDF (`/dashboard/comprobantes` → pestaña *Descarga XML / CDR / PDF*)

Permite descargar directamente desde SUNAT los archivos oficiales **XML**, **CDR** y **PDF** en un paquete `.zip` organizado en carpetas (`XML/`, `CDR/`, `PDF/`).

```mermaid
flowchart LR
    O["Origen: Propuesta SIRE,<br/>Lista guardada o Individual"] --> CACHE{"¿Ya está en<br/>caché local?"}
    CACHE -->|"Sí"| ZERO["Recupera al instante<br/>(0 créditos)"]
    CACHE -->|"No"| SUNAT["Descarga XML/CDR/PDF desde SUNAT<br/>(1 crédito por comprobante nuevo)"]
    ZERO --> ZIP["Paquete .ZIP consolidado +<br/>Vista previa PDF e Ítems UBL"]
    SUNAT --> ZIP
```

### 7.1 Pasos para descargar
1. Entra a **Comprobantes** y cambia a la pestaña superior **Descarga XML / CDR / PDF**.
2. Elige el origen: **Desde Propuesta SIRE**, **Desde Lista guardada** (creada con *Guardar data*) o **Comprobante individual**.
3. Activa los interruptores de los formatos que deseas incluir (**XML**, **CDR**, **PDF**) y haz clic en **Iniciar descarga masiva**.
4. Al terminar el progreso en vivo:
   - Haz clic en **Descargar paquete ZIP** para bajar todos los archivos juntos.
   - En cada fila puedes hacer clic en **Ítems** (para ver el detalle de productos/servicios del XML), **PDF** (vista previa integrada), **XML** o **CDR**.

### 7.2 Cómo funcionan los Créditos y la Caché Local
- Cada comprobante nuevo descargado desde SUNAT consume **1 crédito** (registrado en **Resumen operativo → Últimos movimientos de créditos**).
- Si vuelves a solicitar un comprobante que ya fue descargado antes para esa empresa, se entrega desde **caché local con costo de 0 créditos**.
- Si SUNAT no dispone de PDF para un comprobante pero sí del XML, el sistema genera automáticamente su representación impresa PDF localmente.

---

## 8. Conversor XML a PDF (`/dashboard/xml-pdf`)

Convierte cualquier comprobante **XML UBL 2.1** (Factura, Boleta, Nota de Crédito o Nota de Débito) en una representación impresa PDF profesional, **al instante y sin consumir créditos**.

1. Arrastra tu archivo `.xml` al recuadro de carga (o haz clic para seleccionarlo).
2. Automáticamente verás el resumen del emisor, cliente, ítems e importes extraídos del XML.
3. Personaliza opcionalmente el **color de marca**, **logotipo (PNG/JPG)**, **nombre comercial** y **pie de página**.
4. Usa **Vista previa** para revisarlo en pantalla o **Descargar PDF** para guardarlo de inmediato.

---

## 9. Preguntas Frecuentes (FAQ)

- **¿Por qué una empresa muestra "SIRE Pendiente" o "CPE Pendiente"?**
  Porque aún no tiene registradas sus credenciales de API SUNAT. Si el usuario SOL es **Primario** y ya creaste los aplicativos en el portal SUNAT, usa el botón **Obtener SIRE/CPE** en **Empresas**. Si usas usuario **Secundario**, haz clic en el ícono de **Editar (lápiz)** en **Empresas** e ingrésalas manualmente.
- **Si ya validé mis comprobantes desde Libros SIRE, ¿se pierden si cierro el navegador?**
  No. Tanto la propuesta SIRE como el lote de validación y el estado SUNAT de cada comprobante quedan guardados permanentemente en tu espacio de trabajo.
- **¿Puedo cambiar de empresa mientras tengo varias propuestas guardadas?**
  Sí. Cada empresa mantiene de forma completamente separada sus propuestas SIRE, listas guardadas y lotes de validación.


---

## 7. Módulo Buzón Electrónico SOL (`/dashboard/buzon`)

Permite revisar desde una sola bandeja las notificaciones oficiales de SUNAT de una empresa o de **todas las empresas del estudio contable**.

### Qué incluye
- **Resumen ejecutivo:** contadores de *No leídos*, *Urgentes*, *Con adjuntos* y *Citaciones / Resoluciones*.
- **Clasificación automática de prioridad:** marca como **Urgente** las esquelas de citación, cartas inductivas, órdenes de pago, resoluciones de multa o ejecución coactiva y requerimientos de fiscalización.
- **Sincronización en vivo:** presiona **Sincronizar Buzón SOL** para consultar directamente tu portal SOL (1 empresa o todas a la vez) con barra de progreso en tiempo real.
- **Gestión y adjuntos:** marca mensajes como leídos/no leídos, filtra por categoría o texto y descarga los documentos PDF adjuntos con caché local.

---

## 8. Módulo Tareas Programadas (`/dashboard/tareas`)

Automatiza la revisión periódica de SUNAT en hora oficial de Perú (`America/Lima`) sin intervención manual.

### Cómo programar una tarea
1. Ingresa a **Tareas programadas** y haz clic en **Nueva tarea programada**.
2. Selecciona la **Empresa** y el tipo de acción:
   - **Revisión de Buzón Electrónico SOL:** sincroniza la bandeja y avisa cuando llegan notificaciones nuevas (opcionalmente solo si son urgentes).
   - **Consulta de Propuesta SIRE:** actualiza automáticamente RCE Compras o RVIE Ventas del periodo vigente.
3. Elige una frecuencia predefinida (*Lunes a viernes · 8:00 AM*, *Todos los días · 8:00 AM*, *Cada 6 horas*, etc.) o un horario personalizado.
4. Selecciona el canal de aviso (**Correo electrónico**, **WhatsApp** o solo registro en el panel).
5. Usa el interruptor para pausar o reactivar la tarea en cualquier momento, o pulsa **Ejecutar ahora** para probarla al instante.


---

## 9. Módulo SPOT SUNAT (`/dashboard/spot`)

Permite consultar **Detracciones**, **Percepciones** y **Retenciones** de SUNAT aunque el rango de fechas supere un mes.

### Cómo usarlo
1. Selecciona la empresa activa en el selector superior.
2. Elige el tipo de operación (**Detracciones**, **Percepciones** o **Retenciones**), tu rol (**Proveedor / Sujeto** o **Adquirente / Agente**) y el rango de fechas (hasta 24 meses).
3. Pulsa **Consultar SPOT**. El sistema divide automáticamente el rango en ventanas mensuales, consulta en paralelo (máx. 2 por RUC), elimina duplicados y muestra el monto consolidado.
4. Usa el buscador interno o haz clic en **Exportar Excel** para descargar el reporte completo en `.xlsx`.

---

## 10. Nivel 1 — Gobierno SaaS (`/superadmin`)

Disponible exclusivamente para usuarios administradores de la plataforma (`IsPlatformAdmin = true`):
- Visión global de estudios contables registrados, empresas gestionadas y créditos circulantes.
- **Plan y módulos:** permite cambiar el plan (`Starter`, `Pro`, `Enterprise`), activar/suspender un estudio y habilitar o deshabilitar módulos (`SIRE`, `Comprobantes`, `Buzón SOL`, `SPOT`).
- **Ajustar créditos:** recarga o descuenta créditos registrando el motivo obligatorio en el historial contable de movimientos (`CreditoMovimientos`).
