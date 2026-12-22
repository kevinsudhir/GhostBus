import '@fontsource-variable/cabin/wdth.css';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createHubConnection } from './live/hubConnection';
import { LivePage } from './live/LivePage';
import { createLiveStore } from './live/liveStore';
import './styles.css';

const store = createLiveStore(createHubConnection());
store.start(); // Runs for as long as the page is open.

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <LivePage store={store} />
  </StrictMode>,
);
