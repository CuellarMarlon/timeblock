import { useId } from "react";
import { etiquetaNivelComplejidad, etiquetaTipoActividad } from "../../api/bloques";
import { nombreDe, type Catalogos } from "../../api/catalogos";
import type { ParametrosHorario, ResumenHorario as DatosResumen } from "../../api/horarios";

interface ResumenHorarioProps {
  resumen: DatosResumen;
  parametros?: ParametrosHorario | null;
  catalogos: Catalogos;
}

function formatearPromedio(valor: number): string {
  return valor.toFixed(2).replace(".", ",");
}

function Estado({ cumple }: { cumple: boolean | null }) {
  if (cumple === null) return <span>—</span>;
  return <span className="badge">{cumple ? "Cumple" : "No cumple"}</span>;
}

export function ResumenHorario({ resumen, parametros, catalogos }: ResumenHorarioProps) {
  const titulo = useId();
  const cobertura = resumen.cobertura;
  const coberturaCumplida =
    cobertura && cobertura.length > 0
      ? cobertura.every((fila) => fila.bloquesUtilizados >= fila.bloquesRequeridos)
      : null;

  return (
    <section className="module-panel" aria-labelledby={titulo}>
      <h2 id={titulo}>Resumen del horario</h2>

      <div className="card">
        <table className="table">
          <caption className="visually-hidden">Resultado de cada criterio</caption>
          <thead>
            <tr>
              <th scope="col">Criterio</th>
              <th scope="col">Solicitado</th>
              <th scope="col">Resultado</th>
              <th scope="col">Estado</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <th scope="row">Imparticiones</th>
              <td>{parametros ? parametros.cantidadImparticiones : "—"}</td>
              <td>{resumen.imparticiones}</td>
              <td>
                <Estado
                  cumple={
                    parametros ? parametros.cantidadImparticiones === resumen.imparticiones : null
                  }
                />
              </td>
            </tr>
            <tr>
              <th scope="row">Bloques distintos</th>
              <td>—</td>
              <td>{resumen.bloquesDistintos}</td>
              <td>
                <Estado cumple={null} />
              </td>
            </tr>
            {(["teoria", "practica", "laboratorio"] as const).map((tipo) => (
              <tr key={tipo}>
                <th scope="row">{etiquetaTipoActividad(tipo)}</th>
                <td>{parametros ? `${parametros.proporciones[tipo]} %` : "—"}</td>
                <td>
                  {resumen.porTipo[tipo]}{" "}
                  {resumen.porTipo[tipo] === 1 ? "impartición" : "imparticiones"}
                </td>
                <td>
                  <Estado cumple={null} />
                </td>
              </tr>
            ))}
            <tr>
              <th scope="row">Complejidad</th>
              <td>{parametros ? etiquetaNivelComplejidad(parametros.nivelComplejidad) : "—"}</td>
              <td>
                {etiquetaNivelComplejidad(resumen.nivelComplejidad)} (promedio{" "}
                {formatearPromedio(resumen.complejidadPromedio)})
              </td>
              <td>
                <Estado
                  cumple={
                    parametros ? parametros.nivelComplejidad === resumen.nivelComplejidad : null
                  }
                />
              </td>
            </tr>
            <tr>
              <th scope="row">Cobertura mínima</th>
              <td>{parametros ? `${parametros.coberturaMinima} %` : "—"}</td>
              <td>{cobertura ? "Detalle por asignatura" : "No disponible"}</td>
              <td>
                <Estado cumple={coberturaCumplida} />
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      {cobertura && cobertura.length > 0 ? (
        <div className="card">
          <table className="table">
            <caption className="visually-hidden">Cobertura por asignatura</caption>
            <thead>
              <tr>
                <th scope="col">Asignatura</th>
                <th scope="col">Bloques seleccionados</th>
                <th scope="col">Bloques requeridos</th>
                <th scope="col">Bloques utilizados</th>
                <th scope="col">Estado</th>
              </tr>
            </thead>
            <tbody>
              {cobertura.map((fila) => (
                <tr key={fila.asignaturaId}>
                  <th scope="row">{nombreDe(catalogos.asignaturas, fila.asignaturaId)}</th>
                  <td>{fila.bloquesSeleccionados}</td>
                  <td>{fila.bloquesRequeridos}</td>
                  <td>{fila.bloquesUtilizados}</td>
                  <td>
                    <Estado cumple={fila.bloquesUtilizados >= fila.bloquesRequeridos} />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <p className="notice" role="status">
          La cobertura por asignatura solo se calcula al generar el horario: la selección de
          candidatos no se conserva.
        </p>
      )}
    </section>
  );
}
