/**
 * Estados de asistencia y utilidades para mostrarlos en las pantallas de M6-18.
 *
 * Los valores siguen el contrato de la API
 * (docs/api/endpoints/asistencia.md): cadenas sin tildes. La falta de registro
 * no es un estado de asistencia: la API la devuelve como `null`.
 */

/**
 * Estados que la API acepta y devuelve para una asistencia registrada.
 *
 * Son los cuatro estados del diseño de la base de datos. Los nombres exactos
 * están pendientes de confirmar (decisión 1 del contrato); si cambian, basta
 * con editar esta lista y el compilador señala el resto de los sitios.
 */
export const ESTADOS_ASISTENCIA = [
  'presente',
  'ausente',
  'tardanza',
  'justificada',
] as const;

/** Estado de una asistencia que sí está registrada. */
export type EstadoAsistencia = (typeof ESTADOS_ASISTENCIA)[number];

/**
 * Lo que la interfaz puede mostrar para un estudiante en una impartición:
 * alguno de los estados registrados o `sinRegistro`, que representa que todavía
 * no hay registro. `sinRegistro` nunca equivale a `ausente`.
 *
 * Cada valor es también el sufijo de la clase de la insignia, definida en
 * estadoAsistencia.css: `badge badge--<valor>`.
 */
export type EstadoVisual = EstadoAsistencia | 'sinRegistro';

/**
 * Registro de asistencia tal como lo devuelven `PUT` y `GET /api/asistencias`.
 * La impartición se identifica con horario, bloque y fecha.
 */
export interface RegistroAsistencia {
  /** Identificador del horario de la impartición. */
  horarioId: string;
  /** Identificador del bloque de contenido de la impartición. */
  bloqueId: string;
  /** Fecha de la impartición, con formato `YYYY-MM-DD`. */
  fecha: string;
  /** Identificador del estudiante. */
  estudianteId: string;
  /** Estado registrado. */
  estado: EstadoAsistencia;
}

/**
 * Elemento de la lista de una impartición: un estudiante con asignación
 * vigente, tenga o no registro.
 */
export interface AsistenciaDeEstudiante {
  /** Identificador del estudiante. */
  estudianteId: string;
  /** Nombre que se muestra en la lista. */
  nombreEstudiante: string;
  /** Estado registrado, o `null` si todavía no hay registro. */
  estado: EstadoAsistencia | null;
}

/**
 * Totales de una lista de asistencia. Los registros faltantes se cuentan aparte
 * de las ausencias, y los estados que el cliente no reconoce van en `otros`
 * para que los totales siempre cuadren.
 */
export interface ResumenAsistencia {
  /** Cantidad de elementos de la lista. */
  total: number;
  /** Elementos sin registro. */
  sinRegistro: number;
  /** Elementos registrados, contados por estado. */
  porEstado: Record<EstadoAsistencia, number>;
  /** Elementos con un estado que no figura en {@link ESTADOS_ASISTENCIA}. */
  otros: number;
}

/** Texto que se muestra al usuario para cada estado visual. */
export const ETIQUETAS_ESTADO: Record<EstadoVisual, string> = {
  sinRegistro: 'Sin registrar',
  presente: 'Presente',
  ausente: 'Ausente',
  tardanza: 'Tardanza',
  justificada: 'Justificada',
};

/**
 * Indica si un valor recibido (por ejemplo, de la API) es un estado de
 * asistencia válido. Sirve como guarda de tipos.
 *
 * @param valor Valor que se quiere comprobar.
 */
export function esEstadoAsistencia(valor: unknown): valor is EstadoAsistencia {
  return (
    typeof valor === 'string' &&
    (ESTADOS_ASISTENCIA as readonly string[]).includes(valor)
  );
}

/**
 * Convierte el estado que devuelve la API en el que se muestra: un estado nulo
 * o ausente pasa a `sinRegistro`, y los registrados se conservan. El resultado
 * se usa como sufijo de clase: `<span className={`badge badge--${estadoVisual(e)}`}>`.
 *
 * @param estado Estado registrado, o `null`/`undefined` si no hay registro.
 */
export function estadoVisual(
  estado: EstadoAsistencia | null | undefined,
): EstadoVisual {
  return estado ?? 'sinRegistro';
}

/**
 * Indica si el estado es una ausencia confirmada. Solo `ausente` lo es: la
 * falta de registro no cuenta como ausencia.
 *
 * @param estado Estado registrado, o `null`/`undefined` si no hay registro.
 */
export function esAusenciaConfirmada(
  estado: EstadoAsistencia | null | undefined,
): boolean {
  return estado === 'ausente';
}

/**
 * Cuenta los elementos de una lista de asistencia por estado, manteniendo
 * separados los registros faltantes de las ausencias.
 *
 * @param items Elementos con su estado; `null` o `undefined` significa sin
 * registro.
 * @returns Los totales; siempre se cumple que `total` es la suma de
 * `sinRegistro`, `otros` y los valores de `porEstado`.
 */
export function resumirAsistencia(
  items: ReadonlyArray<{ estado: string | null | undefined }>,
): ResumenAsistencia {
  const resumen: ResumenAsistencia = {
    total: items.length,
    sinRegistro: 0,
    porEstado: { presente: 0, ausente: 0, tardanza: 0, justificada: 0 },
    otros: 0,
  };

  for (const item of items) {
    if (item.estado === null || item.estado === undefined) {
      // Sin registro: se cuenta aparte y nunca como ausencia.
      resumen.sinRegistro += 1;
    } else if (esEstadoAsistencia(item.estado)) {
      resumen.porEstado[item.estado] += 1;
    } else {
      // Estado que este cliente no conoce: se cuenta para que el total cuadre.
      resumen.otros += 1;
    }
  }

  return resumen;
}
