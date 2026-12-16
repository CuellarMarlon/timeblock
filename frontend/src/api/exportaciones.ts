import type { FiltrosReporte, OrdenReporte, TipoReporte } from "./reportes";

const API_BASE_URL = (import.meta.env.VITE_API_URL || "http://localhost:5131").replace(/\/+$/, "");

export type RecursoExportable =
  | "personas"
  | "cuentas"
  | "programas"
  | "asignaturas"
  | "aulas"
  | "matriculas";

export interface ExportacionReporte extends FiltrosReporte, OrdenReporte {
  page?: number;
  pageSize?: number;
  incluirGraficos?: boolean;
}

export interface ResultadoDescarga {
  blob: Blob;
  nombre: string;
}

export async function exportarReportePdf(
  reporte: TipoReporte,
  consulta: ExportacionReporte,
  signal?: AbortSignal,
): Promise<ResultadoDescarga> {
  return descargarPdf(`/api/exportaciones/reportes/${reporte}`, consulta, signal);
}

export async function exportarListadoPdf(
  recurso: RecursoExportable,
  filtros: Record<string, string | number | boolean | undefined> = {},
  signal?: AbortSignal,
): Promise<ResultadoDescarga> {
  return descargarPdf(`/api/exportaciones/listados/${recurso}`, filtros, signal);
}

export async function exportarMisDatosPdf(signal?: AbortSignal): Promise<ResultadoDescarga> {
  return descargarPdf("/api/exportaciones/mis-datos", {} , signal);
}

export async function obtenerMisDatos(signal?: AbortSignal): Promise<unknown> {
  const response = await fetch(`${API_BASE_URL}/api/exportaciones/mis-datos`, {
    credentials: "include",
    headers: { Accept: "application/json" },
    signal,
  });
  const body = await leerRespuesta(response);
  if (!response.ok) throw crearErrorHttp(response.status, body);
  return body;
}

async function descargarPdf(
  ruta: string,
  consulta: Record<string, string | number | boolean | undefined>,
  signal?: AbortSignal,
): Promise<ResultadoDescarga> {
  const params = new URLSearchParams();
  Object.entries(consulta).forEach(([clave, valor]) => {
    if (valor !== undefined && valor !== null && valor !== "") params.set(clave, String(valor));
  });
  const url = `${API_BASE_URL}${ruta}${params.size ? `?${params}` : ""}`;
  const response = await fetch(url, {
    credentials: "include",
    headers: { Accept: "application/pdf, application/problem+json, application/json" },
    signal,
  });
  if (!response.ok) {
    const body = await leerRespuesta(response);
    throw crearErrorHttp(response.status, body);
  }
  const blob = await response.blob();
  const disposition = response.headers.get("Content-Disposition") ?? "";
  const nombre = disposition.match(/filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i);
  return {
    blob,
    nombre: decodeURIComponent(nombre?.[1] ?? nombre?.[2] ?? "reporte.pdf"),
  };
}

async function leerRespuesta(response: Response): Promise<unknown> {
  const tipo = response.headers.get("Content-Type") ?? "";
  if (tipo.includes("json")) {
    try { return await response.json(); } catch { return undefined; }
  }
  try { return await response.text(); } catch { return undefined; }
}

function crearErrorHttp(status: number, body: unknown): Error {
  if (typeof body === "object" && body !== null) {
    const detalle = (body as { detail?: string; title?: string }).detail;
    const titulo = (body as { title?: string }).title;
    return new Error(detalle || titulo || `No se pudo completar la operación (${status}).`);
  }
  return new Error(typeof body === "string" && body ? body : `No se pudo completar la operación (${status}).`);
}
