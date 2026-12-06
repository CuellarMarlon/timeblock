import { describe, expect, it } from 'vitest';
import {
  ESTADOS_ASISTENCIA,
  ETIQUETAS_ESTADO,
  esAusenciaConfirmada,
  esEstadoAsistencia,
  estadoVisual,
} from './estadoAsistencia';

describe('estadoVisual', () => {
  it('muestra "sinRegistro" cuando no hay registro', () => {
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
