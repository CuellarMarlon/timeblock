import { useState } from "react";
import {
  exportarListadoPdf,
  exportarMisDatosPdf,
  type RecursoExportable,
} from "../../api/exportaciones";
import type { Rol } from "../../api/sesion";

type RecursoConfig = { id: RecursoExportable; titulo: string; roles: Rol[] };
const RECURSOS: RecursoConfig[] = [
  { id: "personas", titulo: "Personas", roles: ["administrador", "coordinador", "jefeDepartamento"] },
  { id: "cuentas", titulo: "Cuentas", roles: ["administrador"] },
  { id: "programas", titulo: "Programas", roles: ["administrador", "coordinador", "jefeDepartamento"] },
  { id: "asignaturas", titulo: "Asignaturas", roles: ["administrador", "coordinador", "jefeDepartamento"] },
  { id: "aulas", titulo: "Aulas", roles: ["administrador", "coordinador", "jefeDepartamento", "estudiante"] },
  { id: "matriculas", titulo: "Matrículas", roles: ["administrador", "coordinador", "estudiante"] },
];

export function ExportacionesPanel({ rol }: { rol: Rol }) {
  const [cargando, setCargando] = useState("");
  const [error, setError] = useState("");

  async function descargar(recurso: RecursoExportable) {
    setCargando(recurso);
    setError("");
    try {
      const filtros = recurso === "personas" && rol === "jefeDepartamento" ? { tipoPerfil: "coordinador" } : {};
      const archivo = await exportarListadoPdf(recurso, filtros);
      guardarArchivo(archivo.blob, archivo.nombre);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo exportar el listado.");
    } finally { setCargando(""); }
  }


  async function descargarMisDatos() {
    setCargando("pdf-mis-datos");
    setError("");
    try {
      const archivo = await exportarMisDatosPdf();
      guardarArchivo(archivo.blob, archivo.nombre);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo exportar tu información.");
    } finally { setCargando(""); }
  }

  return (
    <section className="reportes-listados" aria-labelledby="reportes-listados-titulo">
      <div className="reportes-resultados-heading">
        <div>
          <p className="reportes-eyebrow">DOCUMENTOS</p>
          <h2 id="reportes-listados-titulo">Exportación de listados y datos personales</h2>
          <p>Descarga listados disponibles para tu perfil o consulta tu propia información.</p>
        </div>
      </div>
      <div className="reportes-listados-grid">
        {RECURSOS.filter((item) => item.roles.includes(rol)).map((item) => (
          <article className="card reportes-listado-card" key={item.id}>
            <div><h3>{item.titulo}</h3><p>Documento PDF del listado autorizado.</p></div>
            <button className="btn btn-secondary" type="button" disabled={Boolean(cargando)} onClick={() => void descargar(item.id)}>
              {cargando === item.id ? "Generando…" : "Descargar PDF"}
            </button>
          </article>
        ))}
      </div>
      <div className="reportes-mis-datos card">
        <div><h3>Mis datos</h3><p>Información correspondiente exclusivamente a tu cuenta y perfil.</p></div>
        <div className="reportes-exportacion-acciones">
          <button className="btn btn-primary" type="button" disabled={Boolean(cargando)} onClick={() => void descargarMisDatos()}>
            {cargando === "pdf-mis-datos" ? "Generando…" : "Descargar mis datos en PDF"}
          </button>
        </div>
      </div>
      {error && <p className="reportes-exportacion-error" role="alert">{error}</p>}
    </section>
  );
}

function guardarArchivo(blob: Blob, nombre: string) {
  const url = URL.createObjectURL(blob);
  const enlace = document.createElement("a");
  enlace.href = url;
  enlace.download = nombre;
  document.body.appendChild(enlace);
  enlace.click();
  enlace.remove();
  URL.revokeObjectURL(url);
}
