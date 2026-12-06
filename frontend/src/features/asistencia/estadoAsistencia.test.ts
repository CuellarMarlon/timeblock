import { describe, expect, it } from 'vitest';
import {
  ESTADOS_ASISTENCIA,
  ETIQUETAS_ESTADO,
  esAusenciaConfirmada,
  esEstadoAsistencia,
  estadoVisual,
  resumirAsistencia,
} from './estadoAsistencia';

// Pruebas de las utilidades de estados de asistencia (M6-18). Comprueban sobre
// todo que la falta de registro y la ausencia confirmada nunca se confundan.

// estadoVisual: qué estado se muestra según lo que devuelve la API.
describe('estadoVisual', () => {
  it('muestra "sinRegistro" cuando no hay registro', () => {
    // La API devuelve null; undefined cubre un campo ausente.
    expect(estadoVisual(null)).toBe('sinRegistro');
    expect(estadoVisual(undefined)).toBe('sinRegistro');
  });

  it('conserva cada estado registrado', () => {
    for (const estado of ESTADOS_ASISTENCIA) {
      expect(estadoVisual(estado)).toBe(estado);
    }
  });

  it('no confunde la falta de registro con una ausencia', () => {
    expect(estadoVisual(null) === estadoVisual('ausente')).toBe(false);
  });
});

// ETIQUETAS_ESTADO: los textos que ve el usuario.
describe('ETIQUETAS_ESTADO', () => {
  it('tiene una etiqueta distinta para cada estado visual', () => {
    // Los cuatro estados registrados más "sinRegistro".
    const etiquetas = Object.values(ETIQUETAS_ESTADO);
    expect(etiquetas.length).toBe(ESTADOS_ASISTENCIA.length + 1);
    expect(new Set(etiquetas).size).toBe(etiquetas.length);
  });

  it('nombra por separado "Sin registrar" y "Ausente"', () => {
    expect(ETIQUETAS_ESTADO.sinRegistro).toBe('Sin registrar');
    expect(ETIQUETAS_ESTADO.ausente).toBe('Ausente');
  });
});

// esAusenciaConfirmada: solo "ausente" cuenta como ausencia confirmada.
describe('esAusenciaConfirmada', () => {
  it('solo es verdadera para el estado "ausente"', () => {
    expect(esAusenciaConfirmada('ausente')).toBe(true);
    expect(esAusenciaConfirmada('presente')).toBe(false);
    expect(esAusenciaConfirmada('tardanza')).toBe(false);
    expect(esAusenciaConfirmada('justificada')).toBe(false);
  });

  it('es falsa cuando no hay registro', () => {
    expect(esAusenciaConfirmada(null)).toBe(false);
    expect(esAusenciaConfirmada(undefined)).toBe(false);
  });
});

// esEstadoAsistencia: guarda para valores que llegan de fuera del cliente.
describe('esEstadoAsistencia', () => {
  it('acepta los cuatro estados del contrato', () => {
    for (const estado of ESTADOS_ASISTENCIA) {
      expect(esEstadoAsistencia(estado)).toBe(true);
    }
  });

  it('rechaza valores que no son un estado', () => {
    // Distingue mayúsculas, no acepta "sinRegistro" (no es un estado
    // registrado) y descarta valores que no son texto.
    expect(esEstadoAsistencia('AUSENTE')).toBe(false);
    expect(esEstadoAsistencia('sinRegistro')).toBe(false);
    expect(esEstadoAsistencia('')).toBe(false);
    expect(esEstadoAsistencia(null)).toBe(false);
    expect(esEstadoAsistencia(3)).toBe(false);
  });
});

// resumirAsistencia: totales de una lista, con los faltantes aparte.
describe('resumirAsistencia', () => {
  it('devuelve ceros para una lista vacía', () => {
    expect(resumirAsistencia([])).toEqual({
      total: 0,
      sinRegistro: 0,
      porEstado: { presente: 0, ausente: 0, tardanza: 0, justificada: 0 },
      otros: 0,
    });
  });

  it('cuenta por separado los registros faltantes y las ausencias', () => {
    const resumen = resumirAsistencia([
      { estado: null },
      { estado: 'ausente' },
      { estado: 'presente' },
      { estado: null },
      { estado: 'tardanza' },
      { estado: 'justificada' },
    ]);

    expect(resumen.total).toBe(6);
    expect(resumen.sinRegistro).toBe(2);
    expect(resumen.porEstado.ausente).toBe(1);
    expect(resumen.porEstado.presente).toBe(1);
    expect(resumen.porEstado.tardanza).toBe(1);
    expect(resumen.porEstado.justificada).toBe(1);
  });

  it('no suma los registros faltantes a las ausencias', () => {
    const resumen = resumirAsistencia([{ estado: null }, { estado: null }]);

    expect(resumen.sinRegistro).toBe(2);
    expect(resumen.porEstado.ausente).toBe(0);
  });

  it('cuenta aparte los estados desconocidos para que el total cuadre', () => {
    const resumen = resumirAsistencia([
      { estado: 'presente' },
      { estado: 'otroEstado' },
      { estado: undefined },
    ]);

    expect(resumen.otros).toBe(1);
    expect(resumen.sinRegistro).toBe(1);
    // total = sin registro + desconocidos + suma de los estados conocidos.
    expect(
      resumen.sinRegistro +
        resumen.otros +
        Object.values(resumen.porEstado).reduce((a, b) => a + b, 0),
    ).toBe(resumen.total);
  });
});
