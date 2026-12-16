import { CheckCircle2, Info, X, XCircle } from 'lucide-react'
import { usePortalData } from '../../contexts/PortalDataContext'

export function ToastContainer() {
  const { toasts, dismissToast } = usePortalData()
  if (toasts.length === 0) return null

  return (
    <div className="ag-toast-stack" aria-live="polite">
      {toasts.map((t) => (
        <div key={t.id} className={`ag-toast ag-toast-${t.type}`}>
          {t.type === 'success' && <CheckCircle2 size={18} />}
          {t.type === 'error' && <XCircle size={18} />}
          {t.type === 'info' && <Info size={18} />}
          <span>{t.text}</span>
          <button type="button" onClick={() => dismissToast(t.id)} aria-label="Dismiss">
            <X size={15} />
          </button>
        </div>
      ))}
    </div>
  )
}
