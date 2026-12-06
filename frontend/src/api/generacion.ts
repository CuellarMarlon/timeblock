import { apiClient } from "./client";
import type { NivelComplejidad } from "./bloques";
import type { Horario, Proporciones } from "./horarios";

export type DiaSemana = "lunes" | "martes" | "miercoles" | "jueves" | "viernes" | "sabado";

export const DIAS_SEMANA: { value: DiaSemana; label: string }[] = [
  { value: "lunes", label: "Lunes" },
  { value: "martes", label: "Martes" },
  { value: "miercoles", label: "Miércoles" },
  { value: "jueves", label: "Jueves" },
  { value: "viernes", label: "Viernes" },
  { value: "sabado", label: "Sábado" },
];

export const LIMITES_GENERACION = {
  franjasMax: 30,
  bloquesMax: 200,
  imparticionesMax: 1000,
  diasMax: 366,
} as const;

export interface Franja {
  diaSemana: DiaSemana;
  horaInicio: string;
  horaFin: string;
}

export interface DatosGeneracion {
  coordinadorId: string;
  fechaInicio: string;
  fechaFin: string;
  franjas: Franja[];
  bloqueIds: string[];
  cantidadImparticiones: number;
  proporciones: Proporciones;
  coberturaMinima: number;
  nivelComplejidad: NivelComplejidad;
}

export interface GenerarHorario extends DatosGeneracion {
  programaId: string;
}

export function generarHorario(datos: GenerarHorario): Promise<Horario> {
  return apiClient.post<Horario>("/api/horarios/generar", datos);
}

export function regenerarHorario(horarioId: string, datos: DatosGeneracion): Promise<Horario> {
  return apiClient.post<Horario>(`/api/horarios/${horarioId}/regenerar`, datos);
}

export interface ImparticionCorregida {
  bloqueId: string;
  fecha: string;
  horaInicio: string;
  horaFin: string;
  aulaId: string;
}

export function corregirHorario(
  horarioId: string,
  imparticiones: ImparticionCorregida[],
): Promise<Horario> {
  return apiClient.put<Horario>(`/api/horarios/${horarioId}/imparticiones`, { imparticiones });
}
