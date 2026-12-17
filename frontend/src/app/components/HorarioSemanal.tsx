import { useId, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import type { Aula } from "../../api/aulas";
import { etiquetaNivelComplejidad, etiquetaTipoActividad } from "../../api/bloques";
import { nombreDe, type Catalogos } from "../../api/catalogos";
import type { BloqueEnHorario } from "../../api/horarios";
import {
  agruparPorSemana,
  diaDeLaSemana,
  etiquetaAula,
  etiquetaDia,
  formatearFechaLarga,
  formatearRangoSemana,
  horaCorta,
  numeroDelDia,
} from "../semanas";
import "../pages/BloquesHorarios.css";
import "../pages/Generacion.css";

interface HorarioSemanalProps {
  imparticiones: BloqueEnHorario[];
  catalogos: Catalogos;
  aulas: Aula[];
  periodo: string;
}

function claveDe(clase: BloqueEnHorario): string {
  return `${clase.bloqueId}|${clase.fecha}|${clase.horaInicio}`;
}

export function HorarioSemanal({ imparticiones, catalogos, aulas, periodo }: HorarioSemanalProps) {
  const titulo = useId();
  const semanas = useMemo(() => agruparPorSemana(imparticiones), [imparticiones]);
  const [indice, setIndice] = useState(0);
  const [seleccionada, setSeleccionada] = useState<string | null>(null);

  if (semanas.length === 0) {
    return <p role="status">Este horario no tiene clases programadas.</p>;
  }

  const actual = Math.min(indice, semanas.length - 1);
  const semana = semanas[actual];
  const clase = semana.imparticiones.find((candidata) => claveDe(candidata) === seleccionada);

  function irA(destino: number) {
    setIndice(destino);
    setSeleccionada(null);
  }

  return (
    <section className="module-panel" aria-labelledby={titulo}>
      <h2 id={titulo}>Horario por semanas</h2>
      <p>
        Período: <strong>{periodo}</strong> · {semanas.length}{" "}
        {semanas.length === 1 ? "semana" : "semanas"} · {imparticiones.length}{" "}
        {imparticiones.length === 1 ? "clase" : "clases"}
      </p>

      <div className="semana-nav">
        <button
          type="button"
          className="btn"
          disabled={actual === 0}
          onClick={() => irA(actual - 1)}
        >
          ← Semana anterior
        </button>
        <select
          aria-label="Ir a la semana"
          value={actual}
          onChange={(event) => irA(Number(event.target.value))}
        >
          {semanas.map((opcion, posicion) => (
            <option key={opcion.inicio} value={posicion}>
              Semana {posicion + 1} · {formatearRangoSemana(opcion.inicio, opcion.fin)}
            </option>
          ))}
        </select>
        <button
          type="button"
          className="btn"
          disabled={actual === semanas.length - 1}
          onClick={() => irA(actual + 1)}
        >
          Semana siguiente →
        </button>
      </div>

      <p role="status">
        Semana {actual + 1} de {semanas.length}: {formatearRangoSemana(semana.inicio, semana.fin)}
      </p>

      {semana.imparticiones.length === 0 ? (
        <p role="status">No hay clases programadas en esta semana.</p>
      ) : (
        <div className="card">
          <table className="table">
            <caption className="visually-hidden">Clases de la semana</caption>
            <thead>
              <tr>
                <th scope="col">Día</th>
                <th scope="col">Hora</th>
                <th scope="col">Asignatura</th>
                <th scope="col">Aula</th>
                <th scope="col">Bloque</th>
              </tr>
            </thead>
            <tbody>
              {semana.imparticiones.map((fila) => (
                <tr
                  key={claveDe(fila)}
                  className={claveDe(fila) === seleccionada ? "fila-activa" : undefined}
                >
                  <td>
                    {etiquetaDia(diaDeLaSemana(fila.fecha))} {numeroDelDia(fila.fecha)}
                  </td>
                  <td>
                    {horaCorta(fila.horaInicio)} – {horaCorta(fila.horaFin)}
                  </td>
                  <td>{nombreDe(catalogos.asignaturas, fila.asignaturaId)}</td>
                  <td>{etiquetaAula(aulas, fila.aulaId)}</td>
                  <td>
                    <button
                      type="button"
                      className="enlace-boton"
                      aria-pressed={claveDe(fila) === seleccionada}
                      onClick={() => setSeleccionada(claveDe(fila))}
                    >
                      {fila.descripcion}
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {clase && (
        <section aria-label="Detalle del bloque">
          <dl className="card detail-list">
            <dt>Bloque</dt>
            <dd>
              <Link to={`/bloques/${clase.bloqueId}`}>{clase.descripcion}</Link>
              {clase.bloqueActivo === false && " (inactivo)"}
            </dd>
            <dt>Asignatura</dt>
            <dd>{nombreDe(catalogos.asignaturas, clase.asignaturaId)}</dd>
            <dt>Tipo de actividad</dt>
            <dd>{etiquetaTipoActividad(clase.tipoActividad)}</dd>
            <dt>Complejidad</dt>
            <dd>{etiquetaNivelComplejidad(clase.nivelComplejidad)}</dd>
            <dt>Fecha</dt>
            <dd>{formatearFechaLarga(clase.fecha)}</dd>
            <dt>Hora</dt>
            <dd>
              {horaCorta(clase.horaInicio)} – {horaCorta(clase.horaFin)}
            </dd>
            <dt>Aula</dt>
            <dd>{etiquetaAula(aulas, clase.aulaId)}</dd>
            <dt>Período de impartición</dt>
            <dd>{clase.periodoImp ?? periodo}</dd>
          </dl>
        </section>
      )}
    </section>
  );
}
