import type { Aula } from "../api/aulas";
import { DIAS_SEMANA, type DiaSemana, type Franja } from "../api/generacion";
import type { BloqueEnHorario } from "../api/horarios";

const MS_POR_DIA = 86_400_000;

const NOMBRES_DIA = [...DIAS_SEMANA.map((dia) => dia.value), "domingo"] as const;

const ETIQUETAS_DIA: Record<string, string> = {
  lunes: "Lunes",
  martes: "Martes",
  miercoles: "Miércoles",
  jueves: "Jueves",
  viernes: "Viernes",
  sabado: "Sábado",
  domingo: "Domingo",
};

const MESES = [
  "enero",
  "febrero",
  "marzo",
  "abril",
  "mayo",
  "junio",
  "julio",
  "agosto",
  "septiembre",
  "octubre",
  "noviembre",
  "diciembre",
];

export interface Semana {
  inicio: string;
  fin: string;
  imparticiones: BloqueEnHorario[];
}

function aUtc(iso: string): Date {
  const [anio, mes, dia] = iso.split("-").map(Number);
  return new Date(Date.UTC(anio, mes - 1, dia));
}

function aIso(fecha: Date): string {
  return fecha.toISOString().slice(0, 10);
}

export function sumarDias(iso: string, dias: number): string {
  return aIso(new Date(aUtc(iso).getTime() + dias * MS_POR_DIA));
}

export function diasEntre(desde: string, hasta: string): number {
  return Math.round((aUtc(hasta).getTime() - aUtc(desde).getTime()) / MS_POR_DIA);
}

function indiceDia(iso: string): number {
  return (aUtc(iso).getUTCDay() + 6) % 7;
}

export function inicioDeSemana(iso: string): string {
  return sumarDias(iso, -indiceDia(iso));
}

export function diaDeLaSemana(iso: string): DiaSemana | "domingo" {
  return NOMBRES_DIA[indiceDia(iso)];
}

export function etiquetaDia(dia: string): string {
  return ETIQUETAS_DIA[dia] ?? dia;
}

export function horaCorta(hora: string | null | undefined): string {
  return hora ? hora.slice(0, 5) : "";
}

export function numeroDelDia(iso: string): number {
  return aUtc(iso).getUTCDate();
}

export function formatearFechaLarga(iso: string): string {
  const fecha = aUtc(iso);
  return `${fecha.getUTCDate()} de ${MESES[fecha.getUTCMonth()]} de ${fecha.getUTCFullYear()}`;
}

export function formatearRangoSemana(inicio: string, fin: string): string {
  const desde = aUtc(inicio);
  const hasta = aUtc(fin);
  const mismoAnio = desde.getUTCFullYear() === hasta.getUTCFullYear();
  const mismoMes = mismoAnio && desde.getUTCMonth() === hasta.getUTCMonth();

  if (mismoMes) {
    return `del ${desde.getUTCDate()} al ${formatearFechaLarga(fin)}`;
  }
  if (mismoAnio) {
    const inicioCorto = `${desde.getUTCDate()} de ${MESES[desde.getUTCMonth()]}`;
    return `del ${inicioCorto} al ${formatearFechaLarga(fin)}`;
  }
  return `del ${formatearFechaLarga(inicio)} al ${formatearFechaLarga(fin)}`;
}

export function compararImparticiones(a: BloqueEnHorario, b: BloqueEnHorario): number {
  return (
    a.fecha.localeCompare(b.fecha) ||
    horaCorta(a.horaInicio).localeCompare(horaCorta(b.horaInicio)) ||
    a.descripcion.localeCompare(b.descripcion)
  );
}

export function agruparPorSemana(imparticiones: BloqueEnHorario[]): Semana[] {
  if (imparticiones.length === 0) return [];

  const ordenadas = [...imparticiones].sort(compararImparticiones);
  const porSemana = new Map<string, BloqueEnHorario[]>();
  for (const clase of ordenadas) {
    const inicio = inicioDeSemana(clase.fecha);
    porSemana.set(inicio, [...(porSemana.get(inicio) ?? []), clase]);
  }

  const primera = inicioDeSemana(ordenadas[0].fecha);
  const ultima = inicioDeSemana(ordenadas[ordenadas.length - 1].fecha);
  const semanas: Semana[] = [];
  for (let inicio = primera; inicio <= ultima; inicio = sumarDias(inicio, 7)) {
    semanas.push({
      inicio,
      fin: sumarDias(inicio, 6),
      imparticiones: porSemana.get(inicio) ?? [],
    });
  }
  return semanas;
}

export function tieneProgramacion(imparticiones: BloqueEnHorario[]): boolean {
  return imparticiones.some((clase) => clase.horaInicio && clase.horaFin);
}

export function plantillaSemanal(imparticiones: BloqueEnHorario[]): Franja[] {
  const vistas = new Map<string, Franja>();
  for (const clase of imparticiones) {
    if (!clase.horaInicio || !clase.horaFin) continue;
    const dia = diaDeLaSemana(clase.fecha);
    if (dia === "domingo") continue;
    const franja: Franja = {
      diaSemana: dia,
      horaInicio: horaCorta(clase.horaInicio),
      horaFin: horaCorta(clase.horaFin),
    };
    vistas.set(`${dia}|${franja.horaInicio}|${franja.horaFin}`, franja);
  }

  const orden = (dia: DiaSemana) => NOMBRES_DIA.indexOf(dia);
  return [...vistas.values()].sort(
    (a, b) =>
      orden(a.diaSemana) - orden(b.diaSemana) ||
      a.horaInicio.localeCompare(b.horaInicio) ||
      a.horaFin.localeCompare(b.horaFin),
  );
}

export function etiquetaAula(aulas: Aula[], aulaId: string | null): string {
  if (!aulaId) return "Sin aula";
  const aula = aulas.find((candidata) => candidata.id === aulaId);
  return aula ? `${aula.edificio} (capacidad ${aula.capacidad})` : "Aula no disponible";
}
