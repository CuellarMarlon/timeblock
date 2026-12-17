import { listarPersonas } from "../../api/persons";

/*
 * Búsquedas de los selectores del panel de cuentas. Se definen fuera de los
 * componentes para que sean estables y no repitan la consulta en cada render.
 */

/** Busca personas por nombre. Sin texto, devuelve las primeras. */
export function buscarPersonas(texto: string, pageSize: number, signal: AbortSignal) {
  return listarPersonas({ nombre: texto || undefined, page: 1, pageSize }, signal);
}

/** Busca coordinadores por nombre. Sin texto, devuelve los primeros. */
export function buscarCoordinadores(texto: string, pageSize: number, signal: AbortSignal) {
  return listarPersonas(
    { nombre: texto || undefined, tipoPerfil: "coordinador", page: 1, pageSize },
    signal,
  );
}
