export interface StoreDto {
  code: string;
  name: string;
  city: string;
}

export interface ProductStockDto {
  id: string;
  sku: string;
  productName: string;
  category: string;
  storeCode: string;
  storeName: string;
  price: number;
  physicalQuantity: number;
  reservedQuantity: number;
  availableQuantity: number;
  version: number;
  updatedAt: string;
}

export interface ReservationDto {
  id: string;
  sku: string;
  storeCode: string;
  quantity: number;
  customerSessionId: string;
  status: 'Active' | 'Confirmed' | 'Released' | 'Expired';
  createdAt: string;
  expiresAt: string;
}

export interface StockUpdatedEvent {
  sequence: number;
  eventType: string;
  sku: string;
  productName: string;
  storeCode: string;
  delta: number;
  physicalQuantity: number;
  reservedQuantity: number;
  availableQuantity: number;
  version: number;
  occurredAt: string;
  reason: string;
}

export interface ResyncResponse {
  currentSequence: number;
  fullSyncRequired: boolean;
  events: StockUpdatedEvent[];
  snapshot: ProductStockDto[];
}

export interface ReserveStockRequest {
  sku: string;
  storeCode: string;
  quantity: number;
  customerSessionId: string;
  ttlSeconds?: number;
}

export interface ReplenishStockRequest {
  sku: string;
  storeCode: string;
  quantity: number;
  reason?: string;
}

export type RealtimeConnectionStatus =
  | 'Conectado'
  | 'Reconectando'
  | 'Ressincronizando'
  | 'Desconectado';
