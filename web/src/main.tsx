import '@fontsource-variable/hanken-grotesk'
import { createRoot } from 'react-dom/client'
import { App } from './App'
import { readLaunchHash } from './session'
import './styles.css'

createRoot(document.getElementById('root')!).render(<App pairingCode={readLaunchHash()} />)
