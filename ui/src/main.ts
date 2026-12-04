import { createApp } from 'vue'
import './styles/liquidGlass.css'
import App from './App.vue'
import faviconUrl from './assets/favicon.png?inline'

const iconLink = document.createElement('link')
iconLink.rel = 'icon'
iconLink.type = 'image/png'
iconLink.href = faviconUrl
document.head.appendChild(iconLink)

createApp(App).mount('#app')
