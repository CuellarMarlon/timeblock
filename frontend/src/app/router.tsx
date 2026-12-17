import { createBrowserRouter, type RouteObject } from "react-router-dom";
import { AppLayout } from "./layouts/AppLayout";
import { AulaEditarPage } from "./pages/AulaEditarPage";
import { AulaNuevaPage } from "./pages/AulaNuevaPage";
import { AulasPage } from "./pages/AulasPage";
import { BloqueDetallePage } from "./pages/BloqueDetallePage";
import { BloqueEditarPage } from "./pages/BloqueEditarPage";
import { BloqueNuevoPage } from "./pages/BloqueNuevoPage";
import { BloquesPage } from "./pages/BloquesPage";
import { HomePage } from "./pages/HomePage";
import { HorarioDetallePage } from "./pages/HorarioDetallePage";
import { HorarioCorregirPage } from "./pages/HorarioCorregirPage";
import { HorarioGenerarPage } from "./pages/HorarioGenerarPage";
import { HorarioRegenerarPage } from "./pages/HorarioRegenerarPage";
import { HorariosPage } from "./pages/HorariosPage";
import { MatriculaPage } from "./pages/MatriculaPage";
import { NotFoundPage } from "./pages/NotFoundPage";
import { PersonasPage } from "./pages/PersonasPage";
import { ProgramasPage } from "./pages/ProgramasPage";
import { CuentasPage } from "./pages/CuentasPage";
import { DisponibilidadPage } from "./pages/DisponibilidadPage";
import { LoginPage } from "./pages/LoginPage";
import { CuentaPage } from "./pages/CuentaPage";
import { RegenerarSustitutoPage } from "./pages/RegenerarSustitutoPage";
import { RevisionesPage } from "./pages/RevisionesPage";
import { AsistenciaCoordinadorPage } from "./pages/AsistenciaCoordinadorPage";
import { ConsultaAsistenciaPage, MiAsistenciaPage } from "./pages/AsistenciaConsultaPage";
import { ReportesPage } from "./pages/ReportesPage";
import { SolicitudCambioNuevaPage } from "./pages/SolicitudCambioNuevaPage";
import { SolicitudesCambioPage } from "./pages/SolicitudesCambioPage";
import { BandejaSolicitudesCambioPage } from "./pages/BandejaSolicitudesCambioPage";
import { MisHorariosPage } from "./pages/MisHorariosPage";
import { ExportacionesPage } from "./pages/ExportacionesPage";

/** Definición de rutas de la aplicación. Se exporta para poder probarla. */
export const routes: RouteObject[] = [
  { path: "/login", element: <LoginPage /> },
  {
    path: "/",
    element: <AppLayout />,
    children: [
      { index: true, element: <HomePage /> },
      { path: "personas", element: <PersonasPage /> },
      { path: "programas", element: <ProgramasPage /> },
      { path: "matricula", element: <MatriculaPage /> },
      { path: "solicitudes-cambio", element: <SolicitudesCambioPage /> },
      { path: "solicitudes-cambio/bandeja", element: <BandejaSolicitudesCambioPage /> },
      { path: "solicitudes-cambio/nueva", element: <SolicitudCambioNuevaPage /> },
      { path: "bloques", element: <BloquesPage /> },
      { path: "bloques/nuevo", element: <BloqueNuevoPage /> },
      { path: "bloques/:bloqueId", element: <BloqueDetallePage /> },
      { path: "bloques/:bloqueId/editar", element: <BloqueEditarPage /> },
      { path: "horarios", element: <HorariosPage /> },
      { path: "reportes", element: <ReportesPage /> },
      { path: "exportaciones", element: <ExportacionesPage /> },
      { path: "horarios/generar", element: <HorarioGenerarPage /> },
      { path: "horarios/:horarioId", element: <HorarioDetallePage /> },
      { path: "horarios/:horarioId/corregir", element: <HorarioCorregirPage /> },
      { path: "horarios/:horarioId/regenerar", element: <HorarioRegenerarPage /> },
      { path: "aulas", element: <AulasPage /> },
      { path: "aulas/nueva", element: <AulaNuevaPage /> },
      { path: "aulas/:aulaId/editar", element: <AulaEditarPage /> },
      { path: "cuentas", element: <CuentasPage /> },
      { path: "disponibilidad", element: <DisponibilidadPage /> },
      { path: "cuenta", element: <CuentaPage /> },
      { path: "revisiones", element: <RevisionesPage /> },
      { path: "revisiones/:revisionId/regenerar", element: <RegenerarSustitutoPage /> },
      { path: "asistencia/registro", element: <AsistenciaCoordinadorPage /> },
      { path: "asistencia/mi", element: <MiAsistenciaPage /> },
      { path: "asistencia/consulta", element: <ConsultaAsistenciaPage /> },
      { path: "mis-horarios", element: <MisHorariosPage /> },
      { path: "*", element: <NotFoundPage /> },
    ],
  },
];

export const router = createBrowserRouter(routes);
