import '@fontsource-variable/cabin/wdth.css';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, HashRouter, Navigate, Route, Routes } from 'react-router';
import { createHubConnection } from './live/hubConnection';
import { LivePage } from './live/LivePage';
import { createLiveStore } from './live/liveStore';
import { createRecordedConnection } from './live/recordedConnection';
import { ReplayPage } from './replay/ReplayPage';
import { ProblemRoutesPage } from './routes/ProblemRoutesPage';
import { RoutePage } from './routes/RoutePage';
import { isRecorded } from './shared/recorded';
import './styles.css';

const store = createLiveStore(isRecorded ? createRecordedConnection() : createHubConnection());
store.start(); // Runs for as long as the page is open.

// Without a server, only one address opens the application, so the page is named after the # instead.
const Router = isRecorded ? HashRouter : BrowserRouter;

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <Router>
      <Routes>
        <Route path="/" element={isRecorded ? <ReplayPage store={store} /> : <LivePage store={store} />} />
        {!isRecorded && <Route path="/replay" element={<ReplayPage store={store} />} />}
        <Route path="/routes" element={<ProblemRoutesPage store={store} />} />
        <Route path="/routes/:routeId/:date" element={<RoutePage store={store} />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </Router>
  </StrictMode>,
);
