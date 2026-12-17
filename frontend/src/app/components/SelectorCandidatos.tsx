import { useCallback, useId, useState } from "react";
import { ArrowDown, ArrowUp, X } from "lucide-react";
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
import { Pagination } from "./Pagination";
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
  const [page, setPage] = useState(1);
  const [seleccionados, setSeleccionados] = useState<Bloque[]>([]);
  const cargar = useCallback(
    (signal: AbortSignal) =>
      listarBloques({ programaId }, { page, pageSize: MAX_PAGE_SIZE }, signal),
    [programaId, page],
  );
  const bloques = useApiQuery(cargar);

  function elegir(bloque: Bloque, marcado: boolean) {
    setSeleccionados((anteriores) =>
      marcado
        ? [...anteriores.filter((b) => b.id !== bloque.id), bloque]
        : anteriores.filter((b) => b.id !== bloque.id),
    );
    onChange(marcado ? [...orden, bloque.id] : orden.filter((id) => id !== bloque.id));
  }

  return (
    <QueryContent
      query={bloques}
      onRetry={bloques.reload}
      loadingLabel="Cargando bloques del programa…"
      emptyMessage="Este programa no tiene bloques asociados. Asócialos desde Bloques de contenido."
    >
      {(pagina) => (
        <>
          <ListaCandidatos
            bloques={pagina.items.filter((bloque) => bloque.activo !== false)}
            seleccionados={seleccionados}
            catalogos={catalogos}
            orden={orden}
            onChange={onChange}
            onElegir={elegir}
            error={error}
          />
          <Pagination
            label="Paginación de candidatos"
            page={pagina.page}
            pageSize={pagina.pageSize}
            totalItems={pagina.totalItems}
            onPageChange={setPage}
          />
        </>
      )}
    </QueryContent>
  );
}

interface ListaCandidatosProps {
  bloques: Bloque[];
  seleccionados: Bloque[];
  catalogos: Catalogos;
  orden: string[];
  onChange: (orden: string[]) => void;
  onElegir: (bloque: Bloque, marcado: boolean) => void;
  error?: string;
}

function ListaCandidatos({
  bloques,
  seleccionados,
  catalogos,
  orden,
  onChange,
  onElegir,
  error,
}: ListaCandidatosProps) {
  const errorId = `${useId()}-error`;
  const porId = new Map([...seleccionados, ...bloques].map((bloque) => [bloque.id, bloque]));

  const grupos = new Map<string, Bloque[]>();
  for (const id of orden) {
    const bloque = porId.get(id);
    if (!bloque) continue;
    grupos.set(bloque.asignaturaId, [...(grupos.get(bloque.asignaturaId) ?? []), bloque]);
  }

  if (bloques.length === 0 && orden.length === 0) {
    return <p role="status">Este programa no tiene bloques activos para usar como candidatos.</p>;
  }

  return (
    <>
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
                    onChange={(event) => onElegir(bloque, event.target.checked)}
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
                      className="btn-icon table-action"
                      aria-label={`Quitar ${bloque.descripcion}`}
                      title="Quitar candidato"
                      onClick={() => onElegir(bloque, false)}
                    >
                      <X aria-hidden="true" />
                    </button>{" "}
                    <button
                      type="button"
                      className="btn-icon table-action"
                      aria-label={`Subir ${bloque.descripcion}`}
                      title="Subir candidato"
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
                      <ArrowUp aria-hidden="true" />
                    </button>{" "}
                    <button
                      type="button"
                      className="btn-icon table-action"
                      aria-label={`Bajar ${bloque.descripcion}`}
                      title="Bajar candidato"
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
                      <ArrowDown aria-hidden="true" />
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
