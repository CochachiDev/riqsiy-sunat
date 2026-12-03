"use client";

import { useState, type ChangeEvent, type DragEvent } from "react";
import { Download, Eye, FileText, Image as ImageIcon, Palette, RefreshCw, Sparkles, Upload } from "lucide-react";
import { AppShell } from "@/components/layout/app-shell";
import { ApiError, apiFetchBlob, apiRequest } from "@/lib/api-client";
import type { UblParsedDocument } from "@/lib/types";

const BRAND_COLORS = [
  { hex: "#1D4ED8", label: "Azul" },
  { hex: "#0F172A", label: "Grafito" },
  { hex: "#047857", label: "Esmeralda" },
  { hex: "#4338CA", label: "Índigo" },
  { hex: "#B45309", label: "Ámbar" },
];

function XmlPdfContent() {
  const [xmlFile, setXmlFile] = useState<File | null>(null);
  const [logoFile, setLogoFile] = useState<File | null>(null);
  const [parsed, setParsed] = useState<UblParsedDocument | null>(null);
  const [colorHex, setColorHex] = useState("#1D4ED8");
  const [nombreComercial, setNombreComercial] = useState("");
  const [piePagina, setPiePagina] = useState("");

  const [inspecting, setInspecting] = useState(false);
  const [converting, setConverting] = useState(false);
  const [isDragging, setIsDragging] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [toast, setToast] = useState<string | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);

  function clearPreview() {
    if (previewUrl) {
      URL.revokeObjectURL(previewUrl);
      setPreviewUrl(null);
    }
  }

  async function processXmlFile(file: File) {
    setError(null);
    setToast(null);
    clearPreview();

    if (!file.name.toLowerCase().endsWith(".xml")) {
      setError("Selecciona un archivo con extensión .xml (Factura, Boleta o Nota UBL 2.1).");
      return;
    }

    setXmlFile(file);
    setInspecting(true);
    try {
      const formData = new FormData();
      formData.append("xmlFile", file);
      const doc = await apiRequest<UblParsedDocument>("/api/v1/xml-pdf/inspeccionar", {
        method: "POST",
        body: formData,
      });
      setParsed(doc);
      if (doc?.emisorNombreComercial) {
        setNombreComercial(doc.emisorNombreComercial);
      } else {
        setNombreComercial("");
      }
    } catch (err) {
      setParsed(null);
      setError(err instanceof ApiError ? err.message : "No pudimos leer el archivo XML.");
    } finally {
      setInspecting(false);
    }
  }

  function handleFileInput(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    if (file) void processXmlFile(file);
  }

  function handleDrop(e: DragEvent<HTMLLabelElement>) {
    e.preventDefault();
    setIsDragging(false);
    const file = e.dataTransfer.files?.[0];
    if (file) void processXmlFile(file);
  }

  function handleLogoChange(e: ChangeEvent<HTMLInputElement>) {
    setLogoFile(e.target.files?.[0] ?? null);
  }

  async function generatePdf(downloadImmediately: boolean) {
    if (!xmlFile) return;
    setError(null);
    setConverting(true);
    try {
      const formData = new FormData();
      formData.append("xmlFile", xmlFile);
      formData.append("colorPrimarioHex", colorHex);
      if (nombreComercial.trim()) formData.append("nombreComercial", nombreComercial.trim());
      if (piePagina.trim()) formData.append("piePagina", piePagina.trim());
      if (logoFile) formData.append("logoFile", logoFile);

      const { blob, fileName } = await apiFetchBlob("/api/v1/xml-pdf/convertir", {
        method: "POST",
        body: formData,
      });

      clearPreview();
      const url = URL.createObjectURL(blob);
      setPreviewUrl(url);

      if (downloadImmediately) {
        const a = document.createElement("a");
        a.href = url;
        a.download = fileName ?? `${parsed?.serieNumero ?? "comprobante"}.pdf`;
        document.body.appendChild(a);
        a.click();
        a.remove();
        setToast("PDF generado y descargado correctamente (sin consumo de créditos).");
        setTimeout(() => setToast(null), 4500);
      }
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "No se pudo generar el PDF.");
    } finally {
      setConverting(false);
    }
  }

  const currencyPrefix = parsed?.moneda === "USD" ? "US$ " : "S/ ";

  return (
    <div className="space-y-6">
      <div className="flex flex-col justify-between gap-2 sm:flex-row sm:items-center">
        <div>
          <h1 className="text-2xl font-semibold tracking-tight text-gray-900">Conversor XML a PDF</h1>
          <p className="mt-1 text-sm text-gray-500">
            Convierte comprobantes XML UBL 2.1 (Facturas, Boletas y Notas) a representación impresa PDF al instante y sin gastar créditos.
          </p>
        </div>
        <span className="inline-flex items-center gap-1.5 self-start rounded-full bg-emerald-50 px-3.5 py-1.5 text-xs font-semibold text-emerald-700">
          <Sparkles className="h-3.5 w-3.5" />0 créditos · Generación local
        </span>
      </div>

      {toast && (
        <div className="rounded-xl bg-emerald-50 px-4 py-3 text-sm font-medium text-emerald-800">
          {toast}
        </div>
      )}

      {error && (
        <div className="rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm font-medium text-red-800">
          {error}
        </div>
      )}

      <div className="grid grid-cols-1 gap-6 lg:grid-cols-12">
        {/* Columna izquierda: carga y personalización */}
        <div className="space-y-5 lg:col-span-5">
          <label
            onDragOver={(e) => {
              e.preventDefault();
              setIsDragging(true);
            }}
            onDragLeave={() => setIsDragging(false)}
            onDrop={handleDrop}
            className={
              isDragging
                ? "flex cursor-pointer flex-col items-center justify-center rounded-2xl border-2 border-dashed border-blue-500 bg-blue-50/50 p-8 text-center transition"
                : "flex cursor-pointer flex-col items-center justify-center rounded-2xl border-2 border-dashed border-gray-200 bg-white p-8 text-center transition hover:border-blue-400"
            }
          >
            <Upload className="h-9 w-9 text-blue-600" />
            <div className="mt-3 text-sm font-semibold text-gray-900">
              {xmlFile ? xmlFile.name : "Arrastra tu archivo XML aquí o haz clic para seleccionar"}
            </div>
            <div className="mt-1 text-xs text-gray-500">
              Formatos compatibles: Factura, Boleta, Nota de Crédito y Nota de Débito UBL 2.1
            </div>
            <input type="file" accept=".xml" onChange={handleFileInput} className="hidden" />
          </label>

          <div className="space-y-4 rounded-2xl border border-gray-200/80 bg-white p-5">
            <div className="flex items-center gap-2 text-sm font-semibold text-gray-900">
              <Palette className="h-4 w-4 text-blue-600" />
              Personalización de marca
            </div>

            <div>
              <span className="mb-2 block text-xs font-medium text-gray-600">Color principal</span>
              <div className="flex flex-wrap items-center gap-2">
                {BRAND_COLORS.map((c) => (
                  <button
                    key={c.hex}
                    type="button"
                    onClick={() => setColorHex(c.hex)}
                    className={
                      colorHex.toUpperCase() === c.hex
                        ? "inline-flex min-h-[38px] items-center gap-1.5 rounded-xl border-2 border-gray-900 px-3 text-xs font-semibold text-gray-900"
                        : "inline-flex min-h-[38px] items-center gap-1.5 rounded-xl border border-gray-200 px-3 text-xs font-medium text-gray-600 hover:bg-gray-50"
                    }
                  >
                    <span className="h-3.5 w-3.5 rounded-full" style={{ backgroundColor: c.hex }} />
                    {c.label}
                  </button>
                ))}
                <input
                  type="color"
                  aria-label="Color personalizado"
                  value={colorHex}
                  onChange={(e) => setColorHex(e.target.value)}
                  className="h-9 w-10 cursor-pointer rounded-lg border border-gray-200 bg-white p-0.5"
                />
              </div>
            </div>

            <div>
              <label htmlFor="logoUpload" className="mb-1.5 flex items-center gap-1.5 text-xs font-medium text-gray-600">
                <ImageIcon className="h-3.5 w-3.5" />
                Logotipo de empresa (opcional, PNG o JPG)
              </label>
              <input
                id="logoUpload"
                type="file"
                accept="image/png,image/jpeg"
                onChange={handleLogoChange}
                className="block w-full rounded-xl border border-gray-200 px-3 py-2 text-xs text-gray-600 file:mr-3 file:rounded-lg file:border-0 file:bg-gray-100 file:px-3 file:py-1 file:text-xs file:font-semibold file:text-gray-700"
              />
            </div>

            <div>
              <label htmlFor="nombreComercial" className="mb-1 block text-xs font-medium text-gray-600">
                Nombre comercial personalizado (opcional)
              </label>
              <input
                id="nombreComercial"
                value={nombreComercial}
                onChange={(e) => setNombreComercial(e.target.value)}
                placeholder="Usa por defecto la razón social del XML"
                className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
              />
            </div>

            <div>
              <label htmlFor="piePagina" className="mb-1 block text-xs font-medium text-gray-600">
                Nota de pie de página (opcional)
              </label>
              <input
                id="piePagina"
                value={piePagina}
                onChange={(e) => setPiePagina(e.target.value)}
                placeholder="Ej. Cuentas bancarias o texto de representación impresa"
                className="min-h-[40px] w-full rounded-xl border border-gray-200 px-3.5 text-sm outline-none focus:border-blue-600"
              />
            </div>

            <div className="flex flex-wrap gap-2 pt-2">
              <button
                type="button"
                disabled={!xmlFile || converting || inspecting}
                onClick={() => void generatePdf(false)}
                className="inline-flex min-h-[42px] flex-1 items-center justify-center gap-2 rounded-xl border border-gray-200 bg-white px-4 py-2 text-sm font-semibold text-gray-700 hover:bg-gray-50 disabled:opacity-50"
              >
                <Eye className="h-4 w-4" />
                Vista previa
              </button>
              <button
                type="button"
                disabled={!xmlFile || converting || inspecting}
                onClick={() => void generatePdf(true)}
                className="inline-flex min-h-[42px] flex-1 items-center justify-center gap-2 rounded-xl bg-blue-600 px-4 py-2 text-sm font-semibold text-white hover:bg-blue-700 disabled:opacity-50"
              >
                {converting ? <RefreshCw className="h-4 w-4 animate-spin" /> : <Download className="h-4 w-4" />}
                Descargar PDF
              </button>
            </div>
          </div>
        </div>

        {/* Columna derecha: datos extraídos + vista previa PDF */}
        <div className="space-y-5 lg:col-span-7">
          {inspecting ? (
            <div className="rounded-2xl border border-gray-200/80 bg-white p-10 text-center text-sm text-gray-500">
              Leyendo estructura del XML...
            </div>
          ) : !parsed ? (
            <div className="rounded-2xl border border-gray-200/80 bg-white p-12 text-center">
              <FileText className="mx-auto h-10 w-10 text-gray-300" />
              <h2 className="mt-4 text-base font-semibold text-gray-900">
                Selecciona un XML para comenzar
              </h2>
              <p className="mt-1 text-sm text-gray-500">
                Aquí verás el resumen de ítems, importes y la vista previa instantánea del PDF generado.
              </p>
            </div>
          ) : (
            <>
              <div className="rounded-2xl border border-gray-200/80 bg-white p-5">
                <div className="flex flex-wrap items-start justify-between gap-4 border-b border-gray-100 pb-4">
                  <div>
                    <div className="text-xs font-semibold tracking-wide text-blue-600 uppercase">
                      {parsed.tipoNombre}
                    </div>
                    <h2 className="mt-0.5 text-lg font-semibold text-gray-900 tabular-nums">
                      {parsed.serieNumero}
                    </h2>
                    <div className="mt-1 text-xs text-gray-500">
                      Emisor: <span className="font-medium text-gray-800">{parsed.emisorRazonSocial}</span> (RUC{" "}
                      <span className="tabular-nums">{parsed.emisorRuc}</span>)
                    </div>
                    <div className="text-xs text-gray-500">
                      Cliente: <span className="font-medium text-gray-800">{parsed.receptorRazonSocial}</span> (Doc.{" "}
                      <span className="tabular-nums">{parsed.receptorDoc}</span>)
                    </div>
                  </div>
                  <div className="text-right tabular-nums">
                    <div className="text-xs text-gray-500">Emisión: {parsed.fechaEmision}</div>
                    <div className="mt-1 text-2xl font-semibold text-gray-900">
                      {currencyPrefix}
                      {parsed.importeTotal.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </div>
                    <div className="text-xs text-gray-500">
                      IGV: {currencyPrefix}
                      {parsed.igv.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                    </div>
                  </div>
                </div>

                <div className="mt-4 overflow-x-auto">
                  <table className="w-full text-left text-xs">
                    <thead>
                      <tr className="border-b border-gray-100 text-gray-500">
                        <th className="py-2 pr-3">Cant.</th>
                        <th className="py-2 pr-3">Descripción</th>
                        <th className="py-2 pr-3 text-right">V. Unit</th>
                        <th className="py-2 text-right">Subtotal</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-gray-100">
                      {parsed.items.map((it, idx) => (
                        <tr key={idx}>
                          <td className="py-2 pr-3 tabular-nums">
                            {it.cantidad} {it.unidad}
                          </td>
                          <td className="py-2 pr-3 text-gray-800">{it.descripcion}</td>
                          <td className="py-2 pr-3 text-right tabular-nums">
                            {currencyPrefix}
                            {it.valorUnitario.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                          </td>
                          <td className="py-2 text-right font-medium text-gray-900 tabular-nums">
                            {currencyPrefix}
                            {it.totalLinea.toLocaleString("es-PE", { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>

              {previewUrl && (
                <div className="overflow-hidden rounded-2xl border border-gray-200/80 bg-white">
                  <div className="border-b border-gray-100 px-5 py-3 text-xs font-semibold text-gray-700">
                    Vista previa del PDF generado
                  </div>
                  <iframe
                    title="Vista previa PDF"
                    src={previewUrl}
                    className="h-[620px] w-full border-0"
                  />
                </div>
              )}
            </>
          )}
        </div>
      </div>
    </div>
  );
}

export default function XmlPdfPage() {
  return (
    <AppShell>
      <XmlPdfContent />
    </AppShell>
  );
}
