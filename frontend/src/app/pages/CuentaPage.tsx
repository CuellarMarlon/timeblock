import { useCallback, useId } from "react";
import { obtenerPersona, type Perfil } from "../../api/persons";
import type { Rol, Sesion } from "../../api/sesion";
import { useApiQuery } from "../../api/useApiQuery";
import { QueryContent } from "../components/QueryContent";
import { useSesionActual } from "../useSesionActual";
import { CambiarContrasenaForm } from "./CambiarContrasenaForm";
import "./ProgramasPage.css";

const ROL_LABEL: Record<Rol, string> = {
  administrador: "Administrador",
  estudiante: "Estudiante",
  coordinador: "Coordinador académico",
  jefeDepartamento: "Jefe de departamento",
};

/** Datos del perfil que no están en la sesión: solo los de la propia persona. */
function PerfilDatos({ perfil }: { perfil: Perfil }) {
  if (perfil.tipo === "estudiante") {
    return (
      <>
        <dt>Edad</dt>
        <dd>{perfil.edad}</dd>
        <dt>Grupo</dt>
        <dd>{perfil.grupo}</dd>
      </>
    );
  }
  if (perfil.tipo === "coordinador") {
    return (
      <>
        <dt>Especialidad</dt>
        <dd>{perfil.especialidad}</dd>
      </>
    );
  }
  return null;
}

function PerfilPersona({ personaId }: { personaId: string }) {
  const load = useCallback((signal: AbortSignal) => obtenerPersona(personaId, signal), [personaId]);
  const persona = useApiQuery(load);

  return (
    <QueryContent
      query={persona}
      onRetry={persona.reload}
      loadingLabel="Cargando tu perfil…"
      isEmpty={() => false}
    >
      {(datos) => <PerfilDatos perfil={datos.perfil} />}
    </QueryContent>
  );
}

function DatosPersonales({ sesion }: { sesion: Sesion }) {
  return (
    <section className="card form-card" aria-label="Datos personales">
      <h2>Datos personales</h2>
      <dl>
        <dt>Usuario</dt>
        <dd>{sesion.usuario}</dd>
        {sesion.nombre && (
          <>
            <dt>Nombre</dt>
            <dd>{sesion.nombre}</dd>
          </>
        )}
        <dt>Perfil</dt>
        <dd>{ROL_LABEL[sesion.rol]}</dd>
      </dl>
      {sesion.personaId && <PerfilPersona personaId={sesion.personaId} />}
    </section>
  );
}

/** Datos de la cuenta con la sesión abierta y cambio opcional de contraseña. */
export function CuentaPage() {
  const headingId = useId();
  const sesion = useSesionActual();

  return (
    <section className="module" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Mi cuenta</h1>
          <p>Consulta tus datos y cambia tu contraseña si lo necesitas.</p>
        </div>
      </header>

      <QueryContent
        query={sesion}
        onRetry={sesion.reload}
        loadingLabel="Cargando tu cuenta…"
        isEmpty={() => false}
      >
        {(datos) => (
          <>
            <DatosPersonales sesion={datos} />
            <CambiarContrasenaForm />
          </>
        )}
      </QueryContent>
    </section>
  );
}
