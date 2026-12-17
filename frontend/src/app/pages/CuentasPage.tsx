import { useId, useState } from "react";
import { KeyRound, Plus } from "lucide-react";
import { Modal } from "../components/Modal";
import { RequiereAdministrador } from "../components/RequiereAdministrador";
import { SuccessMessage } from "../components/SuccessMessage";
import { Tabs } from "../components/Tabs";
import { CuentaGestion } from "./CuentaGestion";
import { CuentaNuevaForm } from "./CuentaNuevaForm";
import { CuentasLista } from "./CuentasLista";
import { PersonaCuentaForm } from "./PersonaCuentaForm";
import "./ProgramasPage.css";
import "./AdministracionRedesign.css";

const TABS = [
  { id: "existente", label: "Persona existente" },
  { id: "nueva", label: "Persona nueva" },
];

/** Panel de administración de cuentas (solo administrador). */
export function CuentasPage() {
  const headingId = useId();
  const [tab, setTab] = useState("existente");
  const [creando, setCreando] = useState(false);
  const [cuentaId, setCuentaId] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [refreshKey, setRefreshKey] = useState(0);

  function cuentaCreada(id: string, usuario: string) {
    setCreando(false);
    setAviso(`Cuenta «${usuario}» creada correctamente.`);
    setCuentaId(id);
    setRefreshKey((k) => k + 1);
  }

  return (
    <section className="module admin-page" aria-labelledby={headingId}>
      <header className="page-header admin-header">
        <div className="admin-header-content">
          <span className="admin-header-icon">
            <KeyRound aria-hidden="true" />
          </span>
          <div>
            <span className="admin-eyebrow">Administración académica</span>
            <h1 id={headingId}>Cuentas</h1>
            <p>Crea cuentas para las personas y administra su acceso.</p>
          </div>
        </div>
      </header>

      <RequiereAdministrador>
        {aviso && <SuccessMessage message={aviso} />}

        <div className="module-toolbar">
          <button
            type="button"
            className="btn btn-primary"
            aria-label="+ Nueva cuenta"
            onClick={() => {
              setTab("existente");
              setCreando(true);
            }}
          >
            <Plus size={18} aria-hidden="true" /> Nueva cuenta
          </button>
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

        {creando && (
          <Modal title="Nueva cuenta" onClose={() => setCreando(false)}>
            <Tabs label="Tipo de alta" tabs={TABS} active={tab} onChange={setTab} />
            <div role="tabpanel" id={`panel-${tab}`} aria-labelledby={`tab-${tab}`}>
              {tab === "existente" ? (
                <CuentaNuevaForm onCreada={(c) => cuentaCreada(c.id, c.usuario)} />
              ) : (
                <PersonaCuentaForm onCreada={(r) => cuentaCreada(r.cuenta.id, r.cuenta.usuario)} />
              )}
            </div>
          </Modal>
        )}
      </RequiereAdministrador>
    </section>
  );
}
