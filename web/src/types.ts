export type Role = 'till' | 'waiter' | 'kitchen'
export type ItemStatus = 'waiting' | 'preparing' | 'ready' | 'served' | 'cancelled'
export type PaymentMethod = 'cash' | 'card'

/** Tutarlar kuruş, zamanlar Unix milisaniyedir. */
export type Appearance = {
  setupDone: boolean
  name: string
  theme: 'light' | 'dark'
  accentColor: string
  backgroundColor: string | null
  backgroundImage: string | null
  logo: string | null
  fontScale: number
  currency: string
}

/** price: ürün fiyatına eklenen fark, eksi olabilir. */
export type OptionGroup = { name: string; isMultiple: boolean; options: { name: string; price: number }[] }
export type ChosenOption = { group: string; name: string }

export type Product = {
  id: number
  categoryId: number
  name: string
  description: string
  price: number
  image: string | null
  isAvailable: boolean
  trackStock: boolean
  stock: number
  lowStockThreshold: number
  optionGroups: OptionGroup[]
}
export type Category = { id: number; name: string; sendToKitchen: boolean; products: Product[] }

export type TableOrder = {
  id: number
  openedAt: number
  total: number
  remaining: number
  itemCount: number
  readyCount: number
}
export type Table = { id: number; name: string; order: TableOrder | null }
export type Takeaway = { id: number; name: string; order: TableOrder }
export type Section = { id: number; name: string; tables: Table[] }

export type OrderItem = {
  id: number
  productId: number
  productName: string
  /** Seçilenlerin adları, yoksa boş. */
  options: string
  unitPrice: number
  quantity: number
  note: string
  status: ItemStatus
  forKitchen: boolean
  createdBy: string
  createdAt: number
  cancelReason: string | null
  cancelledBy: string | null
}
export type Payment = { id: string; method: PaymentMethod; amount: number; createdAt: number }
/** Adres boşsa müşteri siparişi gelip alır. */
export type Customer = { name: string; phone: string; address: string }
export type Order = {
  id: number
  /** Paket siparişinde null. */
  tableId: number | null
  tableName: string
  customer: Customer | null
  isOpen: boolean
  openedAt: number
  discountPercent: number
  discountAmount: number
  subtotal: number
  discount: number
  total: number
  paid: number
  remaining: number
  items: OrderItem[]
  payments: Payment[]
}

export type KitchenItem = { id: number; productName: string; options: string; quantity: number; note: string; status: ItemStatus; statusChangedAt: number }
export type KitchenTicket = { id: string; tableName: string; createdBy: string; createdAt: number; items: KitchenItem[] }

/** date ve today: "2026-12-19" */
export type DailyReport = {
  date: string
  today: string
  cash: number
  card: number
  orderCount: number
  discount: number
  voided: number
  openCount: number
  openAmount: number
  products: { name: string; quantity: number; amount: number }[]
  cancelled: {
    id: number
    tableName: string
    productName: string
    quantity: number
    amount: number
    reason: string
    cancelledBy: string
    cancelledAt: number
  }[]
}

export type Device = { id: number; name: string; role: Role; isLocal: boolean; createdAt: number; lastSeenAt: number }
export type Backup = { name: string; size: number; createdAt: number }
export type Pairing = { url: string; qrImage: string; expiresAt: number }
export type RecoveryResult = { recoveryCode: string; adminToken: string }
