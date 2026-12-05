import { useId, useState } from "react";
import { RequiereAdministrador } from "../components/RequiereAdministrador";
import { SuccessMessage } from "../components/SuccessMessage";
import { Tabs } from "../components/Tabs";
import { CuentaGestion } from "./CuentaGestion";
import { CuentaNuevaForm } from "./CuentaNuevaForm";
import { CuentasLista } from "./CuentasLista";
import { PersonaCuentaForm } from "./PersonaCuentaForm";
import "./ProgramasPage.css";

const TABS = [
  { id: "existente", label: "Persona existente" },
  { id: "nueva", label: "Persona nueva" },
];

/** Panel de administración de cuentas (solo administrador). */
export function CuentasPage() {
  const headingId = useId();
  const [tab, setTab] = useState("existente");
  const [cuentaId, setCuentaId] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [refreshKey, setRefreshKey] = useState(0);

  function cuentaCreada(id: string, usuario: string) {
    setAviso(`Cuenta «${usuario}» creada correctamente.`);
    setCuentaId(id);
    setRefreshKey((k) => k + 1);
  }

  return (
    <section className="module" aria-labelledby={headingId}>
      <header className="page-header">
        <div>
          <h1 id={headingId}>Cuentas</h1>
          <p>Crea cuentas para las personas y administra su acceso.</p>
        </div>
      </header>

      <RequiereAdministrador>
        {aviso && <SuccessMessage message={aviso} />}

        <Tabs label="Tipo de alta" tabs={TABS} active={tab} onChange={setTab} />

        <div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
          {tab === "existente" ? (
            <CuentaNuevaForm onCreada={(c) => cuentaCreada(c.id, c.usuario)} />
          ) : (
            <PersonaCuentaForm onCreada={(r) => cuentaCreada(r.cuenta.id, r.cuenta.usuario)} />
          )}
        </div>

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
