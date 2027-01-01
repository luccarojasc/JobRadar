import "./style.css"
import { HashRouter } from "react-router"
import { createRoot } from 'react-dom/client'
import { App } from './App'

createRoot(document.getElementById('root')!).render(<HashRouter><App /></HashRouter>)
