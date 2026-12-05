import { useCallback, useId } from "react";
import {
  etiquetaNivelComplejidad,
  etiquetaTipoActividad,
  listarBloques,
  type Bloque,
} from "../../api/bloques";
import { MAX_PAGE_SIZE, nombreDe, type Catalogos } from "../../api/catalogos";
import { useApiQuery } from "../../api/useApiQuery";
import { moverEnGrupo } from "../generacion";
import { QueryContent } from "./QueryContent";
import "../pages/BloquesHorarios.css";
import "../pages/Generacion.css";

interface SelectorCandidatosProps {
  programaId: string;
  catalogos: Catalogos;
  orden: string[];
  onChange: (orden: string[]) => void;
  error?: string;
}

export function SelectorCandidatos({
  programaId,
  catalogos,
  orden,
  onChange,
  error,
}: SelectorCandidatosProps) {
  const cargar = useCallback(
    (signal: AbortSignal) =>
      listarBloques({ programaId }, { page: 1, pageSize: MAX_PAGE_SIZE }, signal),
    [programaId],
  );
  const bloques = useApiQuery(cargar);

  return (
    <QueryContent
      query={bloques}
      onRetry={bloques.reload}
      loadingLabel="Cargando bloques del programa…"
      emptyMessage="Este programa no tiene bloques asociados. Asócialos desde Bloques de contenido."
    >
      {(pagina) => (
        <ListaCandidatos
          bloques={pagina.items.filter((bloque) => bloque.activo !== false)}
          total={pagina.totalItems}
          catalogos={catalogos}
          orden={orden}
          onChange={onChange}
          error={error}
        />
      )}
    </QueryContent>
  );
}

interface ListaCandidatosProps {
  bloques: Bloque[];
  total: number;
  catalogos: Catalogos;
  orden: string[];
  onChange: (orden: string[]) => void;
  error?: string;
}

function ListaCandidatos({
  bloques,
  total,
  catalogos,
  orden,
  onChange,
  error,
}: ListaCandidatosProps) {
  const errorId = `${useId()}-error`;
  const porId = new Map(bloques.map((bloque) => [bloque.id, bloque]));

  const grupos = new Map<string, Bloque[]>();
  for (const id of orden) {
    const bloque = porId.get(id);
    if (!bloque) continue;
    grupos.set(bloque.asignaturaId, [...(grupos.get(bloque.asignaturaId) ?? []), bloque]);
  }

  function alternar(id: string, marcado: boolean) {
    onChange(marcado ? [...orden, id] : orden.filter((actual) => actual !== id));
  }

  if (bloques.length === 0) {
    return <p role="status">Este programa no tiene bloques activos para usar como candidatos.</p>;
  }

  return (
    <>
      {total > bloques.length && (
        <p className="notice" role="status">
          Se muestran los primeros {bloques.length} de {total} bloques.
        </p>
      )}

      <div className="card">
        <table className="table table--seleccion">
          <thead>
            <tr>
              <th scope="col">Incluir</th>
              <th scope="col">Bloque</th>
              <th scope="col">Asignatura</th>
              <th scope="col">Actividad</th>
              <th scope="col">Complejidad</th>
            </tr>
          </thead>
          <tbody>
            {bloques.map((bloque) => (
              <tr key={bloque.id}>
                <td>
                  <input
                    type="checkbox"
                    checked={orden.includes(bloque.id)}
                    aria-label={`Incluir ${bloque.descripcion}`}
                    onChange={(event) => alternar(bloque.id, event.target.checked)}
                  />
                </td>
                <td>{bloque.descripcion}</td>
                <td>{nombreDe(catalogos.asignaturas, bloque.asignaturaId)}</td>
                <td>{etiquetaTipoActividad(bloque.tipoActividad)}</td>
                <td>{etiquetaNivelComplejidad(bloque.nivelComplejidad)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <p aria-live="polite">
        {orden.length} {orden.length === 1 ? "bloque seleccionado" : "bloques seleccionados"}
      </p>
      {error && (
        <p className="field-error" id={errorId}>
          {error}
        </p>
      )}

      {grupos.size > 0 && (
        <div aria-label="Orden de los candidatos" role="group">
          <p>
            El orden se aplica dentro de cada asignatura: todas las clases de un bloque ocurren
            antes que las del siguiente.
          </p>
          {[...grupos.entries()].map(([asignaturaId, lista]) => (
            <div className="candidatos-grupo" key={asignaturaId}>
              <h3>{nombreDe(catalogos.asignaturas, asignaturaId)}</h3>
              <ol className="candidatos-lista">
                {lista.map((bloque, posicion) => (
                  <li key={bloque.id}>
                    <span>{bloque.descripcion}</span>
                    <button
                      type="button"
                      className="btn"
                      aria-label={`Subir ${bloque.descripcion}`}
                      disabled={posicion === 0}
                      onClick={() =>
                        onChange(
                          moverEnGrupo(
                            orden,
                            lista.map((item) => item.id),
                            bloque.id,
                            -1,
                          ),
                        )
                      }
                    >
                      ↑
                    </button>{" "}
                    <button
                      type="button"
                      className="btn"
                      aria-label={`Bajar ${bloque.descripcion}`}
                      disabled={posicion === lista.length - 1}
                      onClick={() =>
                        onChange(
                          moverEnGrupo(
                            orden,
                            lista.map((item) => item.id),
                            bloque.id,
                            1,
                          ),
                        )
                      }
                    >
                      ↓
                    </button>
                  </li>
                ))}
              </ol>
            </div>
          ))}
        </div>
      )}
    </>
  );
}
