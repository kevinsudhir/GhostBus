import '@fontsource-variable/cabin/wdth.css';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router';
import { createHubConnection } from './live/hubConnection';
import { LivePage } from './live/LivePage';
import { createLiveStore } from './live/liveStore';
import { ReplayPage } from './replay/ReplayPage';
import { ProblemRoutesPage } from './routes/ProblemRoutesPage';
import { RoutePage } from './routes/RoutePage';
import './styles.css';

const store = createLiveStore(createHubConnection());
store.start(); // Runs for as long as the page is open.

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <BrowserRouter>
      <Routes>
        <Route path="/" element={<LivePage store={store} />} />
        <Route path="/replay" element={<ReplayPage store={store} />} />
        <Route path="/routes" element={<ProblemRoutesPage store={store} />} />
        <Route path="/routes/:routeId/:date" element={<RoutePage store={store} />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </BrowserRouter>
  </StrictMode>,
);
