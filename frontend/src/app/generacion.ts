import { ApiError } from "../api/errors";
import {
  LIMITES_GENERACION,
  type DatosGeneracion,
  type DiaSemana,
  type Franja,
} from "../api/generacion";
import type { NivelComplejidad } from "../api/bloques";
import { diasEntre } from "./semanas";

export interface FranjaFormulario extends Franja {
  clave: number;
}

export interface ValoresGeneracion {
  programaId: string;
  coordinadorId: string;
  fechaInicio: string;
  fechaFin: string;
  franjas: FranjaFormulario[];
  bloqueIds: string[];
  cantidadImparticiones: string;
  proporciones: { teoria: string; practica: string; laboratorio: string };
  coberturaMinima: string;
  nivelComplejidad: string;
}

export type ErroresGeneracion = Record<string, string>;

export interface MensajeGeneracion {
  titulo: string;
  detalle?: string;
}

export function parsearEntero(texto: string): number | null {
  const limpio = texto.trim();
  return /^-?\d+$/.test(limpio) ? Number(limpio) : null;
}

function errorDeEntero(texto: string, nombre: string, minimo: number, maximo: number) {
  if (!texto.trim()) return `${nombre} es obligatoria.`;
  const valor = parsearEntero(texto);
  if (valor === null) return `${nombre} debe ser un número entero.`;
  if (valor < minimo || valor > maximo) return `${nombre} debe estar entre ${minimo} y ${maximo}.`;
  return null;
}

function aMinutos(hora: string): number {
  const [horas, minutos] = hora.split(":").map(Number);
  return horas * 60 + minutos;
}

function validarFranjas(franjas: FranjaFormulario[], errores: ErroresGeneracion) {
  if (franjas.length === 0) {
    errores.franjas = "Agrega al menos una franja semanal.";
    return;
  }
  if (franjas.length > LIMITES_GENERACION.franjasMax) {
    errores.franjas = `No puedes usar más de ${LIMITES_GENERACION.franjasMax} franjas.`;
    return;
  }

  franjas.forEach((franja, indice) => {
    const base = `franjas[${indice}]`;
    if (!franja.horaInicio) errores[`${base}.horaInicio`] = "Indica la hora de inicio.";
    if (!franja.horaFin) errores[`${base}.horaFin`] = "Indica la hora de fin.";
    if (franja.horaInicio && franja.horaFin && franja.horaInicio >= franja.horaFin) {
      errores[`${base}.horaFin`] = "La hora de fin debe ser posterior a la de inicio.";
    }
  });

  franjas.forEach((franja, indice) => {
    const clave = `franjas[${indice}].horaInicio`;
    if (errores[clave] || !franja.horaInicio || !franja.horaFin) return;
    const solapada = franjas.slice(0, indice).some((otra, anterior) => {
      if (otra.diaSemana !== franja.diaSemana || !otra.horaInicio || !otra.horaFin) return false;
      if (errores[`franjas[${anterior}].horaFin`]) return false;
      return (
        aMinutos(franja.horaInicio) < aMinutos(otra.horaFin) &&
        aMinutos(otra.horaInicio) < aMinutos(franja.horaFin)
      );
    });
    if (solapada) errores[clave] = "Se solapa con otra franja del mismo día.";
  });
}

function validarProporciones(
  proporciones: ValoresGeneracion["proporciones"],
  errores: ErroresGeneracion,
) {
  const tipos = [
    ["teoria", "La proporción de teoría"],
    ["practica", "La proporción de práctica"],
    ["laboratorio", "La proporción de laboratorio"],
  ] as const;

  let hayError = false;
  for (const [tipo, nombre] of tipos) {
    const mensaje = errorDeEntero(proporciones[tipo], nombre, 0, 100);
    if (mensaje) {
      errores[`proporciones.${tipo}`] = mensaje;
      hayError = true;
    }
  }
  if (hayError) return;

  const suma = tipos.reduce((total, [tipo]) => total + Number(proporciones[tipo].trim()), 0);
  if (suma !== 100) {
    errores.proporciones = `Las proporciones deben sumar 100 %. Ahora suman ${suma} %.`;
  }
}

export function validarGeneracion(
  valores: ValoresGeneracion,
  opciones: { exigirPrograma: boolean },
): ErroresGeneracion {
  const errores: ErroresGeneracion = {};

  if (opciones.exigirPrograma && !valores.programaId)
    errores.programaId = "Selecciona un programa.";
  if (!valores.coordinadorId) errores.coordinadorId = "Selecciona el coordinador.";

  if (!valores.fechaInicio) errores.fechaInicio = "La fecha de inicio es obligatoria.";
  if (!valores.fechaFin) errores.fechaFin = "La fecha de fin es obligatoria.";
  if (valores.fechaInicio && valores.fechaFin) {
    const dias = diasEntre(valores.fechaInicio, valores.fechaFin);
    if (dias < 0) {
      errores.fechaFin = "La fecha de fin no puede ser anterior a la de inicio.";
    } else if (dias > LIMITES_GENERACION.diasMax) {
      errores.fechaFin = `El período no puede superar ${LIMITES_GENERACION.diasMax} días.`;
    }
  }

  validarFranjas(valores.franjas, errores);

  if (valores.bloqueIds.length === 0) {
    errores.bloqueIds = "Selecciona al menos un bloque candidato.";
  } else if (valores.bloqueIds.length > LIMITES_GENERACION.bloquesMax) {
    errores.bloqueIds = `No puedes seleccionar más de ${LIMITES_GENERACION.bloquesMax} bloques.`;
  }

  const cantidad = errorDeEntero(
    valores.cantidadImparticiones,
    "La cantidad de imparticiones",
    1,
    LIMITES_GENERACION.imparticionesMax,
  );
  if (cantidad) errores.cantidadImparticiones = cantidad;

  validarProporciones(valores.proporciones, errores);

  const cobertura = errorDeEntero(valores.coberturaMinima, "La cobertura mínima", 0, 100);
  if (cobertura) errores.coberturaMinima = cobertura;

  if (!valores.nivelComplejidad) errores.nivelComplejidad = "Selecciona el nivel de complejidad.";

  return errores;
}

export function construirSolicitud(valores: ValoresGeneracion): DatosGeneracion {
  return {
    coordinadorId: valores.coordinadorId,
    fechaInicio: valores.fechaInicio,
    fechaFin: valores.fechaFin,
    franjas: valores.franjas.map(({ diaSemana, horaInicio, horaFin }) => ({
      diaSemana,
      horaInicio,
      horaFin,
    })),
    bloqueIds: valores.bloqueIds,
    cantidadImparticiones: Number(valores.cantidadImparticiones.trim()),
    proporciones: {
      teoria: Number(valores.proporciones.teoria.trim()),
      practica: Number(valores.proporciones.practica.trim()),
      laboratorio: Number(valores.proporciones.laboratorio.trim()),
    },
    coberturaMinima: Number(valores.coberturaMinima.trim()),
    nivelComplejidad: valores.nivelComplejidad as NivelComplejidad,
  };
}

export function moverEnGrupo(
  orden: string[],
  grupo: string[],
  id: string,
  desplazamiento: -1 | 1,
): string[] {
  const posicion = grupo.indexOf(id);
  const vecino = grupo[posicion + desplazamiento];
  if (posicion < 0 || vecino === undefined) return orden;

  const copia = [...orden];
  const indiceId = copia.indexOf(id);
  const indiceVecino = copia.indexOf(vecino);
  copia[indiceId] = vecino;
  copia[indiceVecino] = id;
  return copia;
}

export function franjaVacia(clave: number, diaSemana: DiaSemana = "lunes"): FranjaFormulario {
  return { clave, diaSemana, horaInicio: "", horaFin: "" };
}

export function mensajeDeGeneracion(error: unknown): MensajeGeneracion | null {
  if (!(error instanceof ApiError)) return null;

  const tipo = error.problem?.type ?? "";
  const detalle = error.problem?.detail;

  if (tipo.endsWith("generacion/sin-solucion")) {
    return {
      titulo: "No existe una programación que cumpla los criterios",
      detalle: detalle ?? "Ajusta las fechas, las franjas o los criterios e inténtalo de nuevo.",
    };
  }
  if (tipo.endsWith("generacion/bloque-no-asociado")) {
    return {
      titulo: "Algún bloque seleccionado no se puede usar en este programa",
      detalle: detalle ?? "Quita los bloques inactivos o que no pertenecen al programa.",
    };
  }
  if (tipo.endsWith("generacion/estado-invalido")) {
    return {
      titulo: "Este horario ya no se puede regenerar",
      detalle: detalle ?? "Solo se pueden regenerar los horarios en estado GENERADO.",
    };
  }
  if (tipo.endsWith("generacion/busqueda-interrumpida") || error.status === 503) {
    return {
      titulo: "La búsqueda se interrumpió antes de terminar",
      detalle:
        "Esto no significa que no exista una solución. Puedes volver a intentarlo o simplificar los criterios. El horario no se modificó.",
    };
  }
  if (error.status === 403) {
    return {
      titulo: "El servidor no permitió generar el horario",
      detalle:
        detalle ??
        "El coordinador indicado no tiene autorización vigente para generar en este programa.",
    };
  }
  return null;
}
