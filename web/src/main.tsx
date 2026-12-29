import { StrictMode, Suspense, lazy } from 'react'
import { createRoot } from 'react-dom/client'
import { BrowserRouter } from 'react-router-dom'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import 'dayjs/locale/vi'
import dayjs from 'dayjs'
import '@fontsource/overpass/400.css'
import '@fontsource/overpass/600.css'
import '@fontsource/overpass/700.css'
import '@fontsource/overpass/900.css'
import './base.css'
import { setSide } from './api'

dayjs.locale('vi')
// Khách không phải tải mã của trang quản lý, và ngược lại.
const Admin = lazy(() => import('./admin/App'))
const Site = lazy(() => import('./site/Site'))
const client = new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 5_000 } } })
const staff = location.pathname === '/admin' || location.pathname.startsWith('/admin/')
setSide(staff ? 'staff' : 'customer')

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={client}>
      <Suspense>{staff ? <BrowserRouter basename="/admin"><Admin /></BrowserRouter> : <BrowserRouter><Site /></BrowserRouter>}</Suspense>
    </QueryClientProvider>
  </StrictMode>,
)
