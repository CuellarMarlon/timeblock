import { useId, useState } from "react";
import { RequiereAdministrador } from "../components/RequiereAdministrador";
import { SuccessMessage } from "../components/SuccessMessage";
import { CuentaGestion } from "./CuentaGestion";
import { CuentaNuevaForm } from "./CuentaNuevaForm";
import { CuentasLista } from "./CuentasLista";
import "./ProgramasPage.css";

/** Panel de administración de cuentas (solo administrador). */
export function CuentasPage() {
  const headingId = useId();
  const [cuentaId, setCuentaId] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [refreshKey, setRefreshKey] = useState(0);

  return (
    <section className="module" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Cuentas</h1>
          <p>Crea cuentas para las personas registradas y administra su acceso.</p>
        </div>
      </header>

      <RequiereAdministrador>
        {aviso && <SuccessMessage message={aviso} />}

        <CuentaNuevaForm
          onCreada={(cuenta) => {
            setAviso(`Cuenta «${cuenta.usuario}» creada correctamente.`);
            setCuentaId(cuenta.id);
            setRefreshKey((k) => k + 1);
          }}
        />

        <CuentasLista
          refreshKey={refreshKey}
          seleccionada={cuentaId}
          onSeleccionar={(id) => {
            setAviso(null);
            setCuentaId(id);
          }}
        />

        {cuentaId && (
          <CuentaGestion
            key={cuentaId}
            cuentaId={cuentaId}
            onCambio={() => setRefreshKey((k) => k + 1)}
          />
        )}
      </RequiereAdministrador>
    </section>
  );
}
