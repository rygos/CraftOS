import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { TenantPage } from './TenantPage';
import './style.css';

const root = document.getElementById('root');
if (!root) throw new Error('Missing root');
createRoot(root).render(<StrictMode>{location.pathname === '/mandanten' ? <TenantPage /> : <App />}</StrictMode>);
