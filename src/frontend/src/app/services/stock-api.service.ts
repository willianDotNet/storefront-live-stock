import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  ProductStockDto,
  ReplenishStockRequest,
  ReservationDto,
  ReserveStockRequest,
  ResyncResponse,
  StoreDto
} from '../models/stock.models';

@Injectable({ providedIn: 'root' })
export class StockApiService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = '/api/stock';

  getStores(): Observable<StoreDto[]> {
    return this.http.get<StoreDto[]>(`${this.baseUrl}/stores`);
  }

  getStocks(storeCode?: string, search?: string, category?: string): Observable<ProductStockDto[]> {
    let params = new HttpParams();
    if (storeCode) params = params.set('storeCode', storeCode);
    if (search) params = params.set('search', search);
    if (category) params = params.set('category', category);
    return this.http.get<ProductStockDto[]>(this.baseUrl, { params });
  }

  getReservations(status?: string): Observable<ReservationDto[]> {
    let params = new HttpParams();
    if (status) params = params.set('status', status);
    return this.http.get<ReservationDto[]>(`${this.baseUrl}/reservations`, { params });
  }

  resync(sinceSequence: number): Observable<ResyncResponse> {
    const params = new HttpParams().set('sinceSequence', sinceSequence.toString());
    return this.http.get<ResyncResponse>(`${this.baseUrl}/resync`, { params });
  }

  reserve(payload: ReserveStockRequest): Observable<ReservationDto> {
    return this.http.post<ReservationDto>(`${this.baseUrl}/reserve`, payload);
  }

  confirmReservation(id: string): Observable<ReservationDto> {
    return this.http.post<ReservationDto>(`${this.baseUrl}/reservations/${id}/confirm`, {});
  }

  releaseReservation(id: string): Observable<ReservationDto> {
    return this.http.post<ReservationDto>(`${this.baseUrl}/reservations/${id}/release`, {});
  }

  replenish(payload: ReplenishStockRequest): Observable<ProductStockDto> {
    return this.http.post<ProductStockDto>(`${this.baseUrl}/replenish`, payload);
  }
}
