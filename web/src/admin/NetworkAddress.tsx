import { useEffect, useState } from 'react'
import { api, errorText } from '../api'
import { Notice, Select } from '../ui'

/** Telefonların kasaya ulaşacağı ağ adresi. Bilgisayarda birden fazla ağ varsa en olası olanı seçili gelir. */
export function useNetworkAddress() {
  const [addresses, setAddresses] = useState<string[] | null>(null)
  const [address, setAddress] = useState('')
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    api.get<{ addresses: string[] }>('/admin/network').then(
      (network) => {
        setAddresses(network.addresses)
        setAddress(network.addresses[0] ?? '')
      },
      (problem) => setError(errorText(problem)),
    )
  }, [])
  return { addresses, address, setAddress, error }
}

export function NetworkAddress({ addresses, address, setAddress, error }: ReturnType<typeof useNetworkAddress>) {
  if (error) return <Notice tone="danger">{error}</Notice>
  if (addresses?.length === 0) return <Notice tone="warn">Bu bilgisayar bir ağa bağlı görünmüyor. Wi-Fi'ye veya modeme bağlanıp bu pencereyi yeniden açın.</Notice>
  if (!addresses || addresses.length < 2) return null
  return (
    <Select label="Telefon açamıyorsa başka bir adres deneyin" value={address} onChange={(event) => setAddress(event.target.value)}>
      {addresses.map((item) => <option key={item} value={item}>{item}</option>)}
    </Select>
  )
}
