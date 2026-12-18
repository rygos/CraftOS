import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { IdsReturn } from './IdsReturn';
import { App } from './App';
import { TenantPage } from './TenantPage';
import '@fontsource-variable/dm-sans/wght.css';
import { signedOutTheme } from './Appearance';
import './style.css';
import './public.css';
import './shell.css';
import './dashboard.css';
import './customers.css';
import './workspaces.css';
import './approvals.css';

if (import.meta.env.DEV && import.meta.env.VITE_CRAFTOS_REACT_TOOLS === '1') {
  void import('react-grab');
  void import('react-scan');
}

document.documentElement.dataset.appearance = signedOutTheme();

const root = document.getElementById('root');
if (!root) throw new Error('Missing root');
const Page = location.pathname === '/mandanten' ? TenantPage : location.pathname === '/ids/rueckgabe' ? IdsReturn : App;
createRoot(root).render(<StrictMode><Page /></StrictMode>);
