import { WifiOff } from 'lucide-react'
import { useEffect, useState } from 'react'
import { isConnected } from './live'

export function ConnectionStatus() {
  const connected = isConnected.use()
  // Sayfa açılırken bir an görünüp kaybolmasın.
  const [visible, setVisible] = useState(false)
  useEffect(() => {
    if (connected) {
      setVisible(false)
      return
    }
    const timer = setTimeout(() => setVisible(true), 2500)
    return () => clearTimeout(timer)
  }, [connected])
  return <div role="status">{visible && <span className="offline"><WifiOff aria-hidden />Bağlantı yok</span>}</div>
}
