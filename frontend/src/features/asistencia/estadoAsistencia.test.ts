import { describe, expect, it } from 'vitest';
import {
  ESTADOS_ASISTENCIA,
  ETIQUETAS_ESTADO,
  esEstadoAsistencia,
} from './estadoAsistencia';

describe('ETIQUETAS_ESTADO', () => {
  it('tiene una etiqueta distinta para cada estado visual', () => {
    const etiquetas = Object.values(ETIQUETAS_ESTADO);
    expect(etiquetas.length).toBe(ESTADOS_ASISTENCIA.length + 1);
    expect(new Set(etiquetas).size).toBe(etiquetas.length);
  });

  it('nombra por separado "Sin registrar" y "Ausente"', () => {
    expect(ETIQUETAS_ESTADO.sinRegistro).toBe('Sin registrar');
    expect(ETIQUETAS_ESTADO.ausente).toBe('Ausente');
  });
});

describe('esEstadoAsistencia', () => {
  it('acepta los cuatro estados del contrato', () => {
    for (const estado of ESTADOS_ASISTENCIA) {
      expect(esEstadoAsistencia(estado)).toBe(true);
    }
  });

  it('rechaza valores que no son un estado', () => {
    expect(esEstadoAsistencia('AUSENTE')).toBe(false);
    expect(esEstadoAsistencia('sinRegistro')).toBe(false);
    expect(esEstadoAsistencia('')).toBe(false);
    expect(esEstadoAsistencia(null)).toBe(false);
    expect(esEstadoAsistencia(3)).toBe(false);
  });
});
