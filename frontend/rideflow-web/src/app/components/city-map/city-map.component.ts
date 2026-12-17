import {
  AfterViewInit,
  Component,
  ElementRef,
  EventEmitter,
  Input,
  OnChanges,
  OnDestroy,
  Output,
  SimpleChanges,
  ViewChild,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import * as L from 'leaflet';
import {
  ActiveCarPosition,
  Landmark,
  MapPoint,
  PickTarget,
  PlaceSearchResult,
} from '../../models/rideflow.models';
import { RideFlowApiService } from '../../services/rideflow-api.service';

@Component({
  selector: 'app-city-map',
  standalone: true,
  imports: [FormsModule],
  template: `
    <section class="map-stage" [class.map-dark]="theme === 'dark'" aria-label="Interactive OpenStreetMap">
      <div #mapContainer class="leaflet-host" aria-label="OpenStreetMap interactive street map"></div>

      <!-- Live OpenStreetMap Place Search Overlay -->
      <div class="map-search-wrap">
        <div class="map-search-bar">
          <input
            id="map-search-input"
            type="text"
            placeholder="Search streets, temples, or areas inside Tuni..."
            [(ngModel)]="searchQuery"
            (keyup.enter)="runSearch()"
          />
          <button id="btn-map-search" type="button" class="mini-btn" (click)="runSearch()">Search</button>
          <button
            id="btn-gps-locate"
            type="button"
            class="mini-btn"
            title="Use my current GPS location as Pickup"
            (click)="locateMe()"
          >
            GPS
          </button>
        </div>

        @if (searchResults().length) {
          <div class="map-search-results">
            @for (place of searchResults(); track place.id) {
              <div class="search-result-row">
                <div class="search-result-info">
                  <strong>{{ place.name }}</strong>
                  <span>{{ place.area }}</span>
                </div>
                <div class="search-result-actions">
                  <button type="button" class="mini-btn" (click)="pickSearchResult(place, 'pickup')">Pickup</button>
                  <button type="button" class="mini-btn" (click)="pickSearchResult(place, 'dropoff')">Drop</button>
                </div>
              </div>
            }
          </div>
        }
      </div>

      @if (pickTarget) {
        <div class="map-banner" role="status">
          <span>Click anywhere inside Tuni to set {{ pickTarget === 'pickup' ? 'Pickup' : 'Drop-off' }}</span>
          <button type="button" class="mini-btn" (click)="cancelPick.emit()">Done</button>
        </div>
      }

      <div class="map-controls">
        <button type="button" class="map-ctrl-btn" aria-label="Zoom in" (click)="zoomIn()">+</button>
        <button type="button" class="map-ctrl-btn" aria-label="Zoom out" (click)="zoomOut()">−</button>
        <button type="button" class="map-ctrl-btn" aria-label="Fit route" (click)="fitRoute()">⌖</button>
      </div>

      <div class="map-legend">
        <span><i class="legend-dot pickup"></i> Pickup</span>
        <span><i class="legend-dot dropoff"></i> Drop-off</span>
        <span><i class="legend-dot car"></i> Drivers</span>
        <span class="route-source-tag">Tuni Zone (4 km)</span>
      </div>
    </section>
  `,
})
export class CityMapComponent implements AfterViewInit, OnChanges, OnDestroy {
  @ViewChild('mapContainer', { static: true }) mapContainer!: ElementRef<HTMLDivElement>;

  @Input() landmarks: Landmark[] = [];
  @Input() center: MapPoint = { lat: 17.3590, lng: 82.5430 };
  @Input() pickupPoint: MapPoint | null = null;
  @Input() pickupLabel = 'Pickup';
  @Input() dropoffPoint: MapPoint | null = null;
  @Input() dropoffLabel = 'Drop-off';
  @Input() routePoints: MapPoint[] = [];
  @Input() approachPoints: MapPoint[] = [];
  @Input() activeCar: ActiveCarPosition | null = null;
  @Input() pickTarget: PickTarget = null;
  @Input() routeSource: string | null = null;
  @Input() theme: 'light' | 'dark' = 'light';

  @Output() landmarkClicked = new EventEmitter<string>();
  @Output() mapPointPicked = new EventEmitter<{ lat: number; lng: number; label: string; target: PickTarget }>();
  @Output() searchPlaceSelected = new EventEmitter<{ place: PlaceSearchResult; target: 'pickup' | 'dropoff' }>();
  @Output() cancelPick = new EventEmitter<void>();

  private readonly api = inject(RideFlowApiService);

  searchQuery = '';
  readonly searchResults = signal<PlaceSearchResult[]>([]);

  private map: L.Map | null = null;
  private hubLayer = L.layerGroup();
  private routeLayer = L.layerGroup();
  private pinLayer = L.layerGroup();
  private ambientLayer = L.layerGroup();
  private activeCarMarker: L.Marker | null = null;
  private ambientTimer: ReturnType<typeof setInterval> | null = null;
  private ambientVehicles: Array<{ marker: L.Marker; lat: number; lng: number; dLat: number; dLng: number }> = [];
  private lastRouteSignature = '';

  ngAfterViewInit(): void {
    const tuniBounds = L.latLngBounds([17.318, 82.495], [17.402, 82.592]);
    this.map = L.map(this.mapContainer.nativeElement, {
      center: [this.center.lat, this.center.lng],
      zoom: 15,
      minZoom: 13,
      maxZoom: 18,
      maxBounds: tuniBounds,
      maxBoundsViscosity: 0.85,
      zoomControl: false,
      attributionControl: true,
    });

    L.tileLayer('https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors',
    }).addTo(this.map);

    // Visual Tuni-only 4 km service area boundary
    L.circle([this.center.lat, this.center.lng], {
      radius: 4000,
      color: '#059669',
      weight: 2,
      dashArray: '8 6',
      fillColor: '#059669',
      fillOpacity: 0.04,
      interactive: false,
    }).addTo(this.map);

    this.hubLayer.addTo(this.map);
    this.routeLayer.addTo(this.map);
    this.ambientLayer.addTo(this.map);
    this.pinLayer.addTo(this.map);

    this.map.on('click', (ev: L.LeafletMouseEvent) => {
      const lat = Number(ev.latlng.lat.toFixed(5));
      const lng = Number(ev.latlng.lng.toFixed(5));
      const label = `Tuni Pin (${lat.toFixed(4)}, ${lng.toFixed(4)})`;
      this.mapPointPicked.emit({ lat, lng, label, target: this.pickTarget });
    });

    this.renderHubs();
    this.initAmbientDrivers();
    this.renderRouteAndPins(true);

    setTimeout(() => this.map?.invalidateSize(), 150);
  }

  ngOnChanges(changes: SimpleChanges): void {
    if (!this.map) return;

    if (changes['landmarks']) {
      this.renderHubs();
      if (!this.ambientVehicles.length) this.initAmbientDrivers();
    }

    if (
      changes['routePoints'] ||
      changes['approachPoints'] ||
      changes['pickupPoint'] ||
      changes['dropoffPoint'] ||
      changes['theme']
    ) {
      this.renderRouteAndPins(Boolean(changes['routePoints'] || changes['pickupPoint'] || changes['dropoffPoint']));
    }

    if (changes['activeCar']) {
      this.renderActiveCar();
    }
  }

  ngOnDestroy(): void {
    if (this.ambientTimer) clearInterval(this.ambientTimer);
    this.map?.remove();
    this.map = null;
  }

  zoomIn(): void {
    this.map?.zoomIn();
  }

  zoomOut(): void {
    this.map?.zoomOut();
  }

  fitRoute(): void {
    if (!this.map) return;
    const coords = this.collectFocusLatLngs();
    if (coords.length >= 2) {
      this.map.fitBounds(L.latLngBounds(coords), { padding: [56, 56], maxZoom: 15 });
    } else if (coords.length === 1) {
      this.map.setView(coords[0], 14);
    } else {
      this.map.setView([this.center.lat, this.center.lng], 12);
    }
  }

  runSearch(): void {
    const q = this.searchQuery.trim();
    if (q.length < 2) {
      this.searchResults.set([]);
      return;
    }
    this.api.searchPlaces(q).subscribe({
      next: (items) => this.searchResults.set(items),
      error: () => this.searchResults.set([]),
    });
  }

  pickSearchResult(place: PlaceSearchResult, target: 'pickup' | 'dropoff'): void {
    this.searchResults.set([]);
    this.searchQuery = '';
    this.searchPlaceSelected.emit({ place, target });
    this.map?.setView([place.lat, place.lng], 14);
  }

  locateMe(): void {
    if (!navigator.geolocation) return;
    navigator.geolocation.getCurrentPosition(
      (pos) => {
        const lat = Number(pos.coords.latitude.toFixed(5));
        const lng = Number(pos.coords.longitude.toFixed(5));
        this.mapPointPicked.emit({
          lat,
          lng,
          label: 'My Live GPS Location',
          target: 'pickup',
        });
        this.map?.setView([lat, lng], 14);
      },
      () => {
        // Fallback smoothly to Tuni center if browser denies geolocation
        this.map?.setView([this.center.lat, this.center.lng], 13);
      }
    );
  }

  private renderHubs(): void {
    this.hubLayer.clearLayers();
    for (const lm of this.landmarks) {
      const marker = L.circleMarker([lm.lat, lm.lng], {
        radius: 5.5,
        color: '#0f172a',
        weight: 1.5,
        fillColor: '#ffffff',
        fillOpacity: 0.95,
      });
      marker.bindTooltip(`${lm.name} (${lm.area})`, { direction: 'top', offset: [0, -6] });
      marker.on('click', (ev: L.LeafletMouseEvent) => {
        L.DomEvent.stopPropagation(ev);
        this.landmarkClicked.emit(lm.id);
      });
      marker.addTo(this.hubLayer);
    }
  }

  private initAmbientDrivers(): void {
    if (!this.landmarks.length || !this.map) return;
    this.ambientLayer.clearLayers();
    this.ambientVehicles = [];

    const seeds = this.landmarks.slice(0, 6);
    for (let i = 0; i < seeds.length; i++) {
      const lm = seeds[i];
      const lat = lm.lat + (i % 2 === 0 ? 0.004 : -0.004);
      const lng = lm.lng + (i % 3 === 0 ? 0.004 : -0.003);
      const icon = L.divIcon({
        className: 'rf-ambient-car',
        html: '<div class="rf-car-dot"></div>',
        iconSize: [12, 12],
        iconAnchor: [6, 6],
      });
      const marker = L.marker([lat, lng], { icon, interactive: false }).addTo(this.ambientLayer);
      this.ambientVehicles.push({
        marker,
        lat,
        lng,
        dLat: (i % 2 === 0 ? 1 : -1) * 0.00018,
        dLng: (i % 3 === 0 ? 1 : -1) * 0.00022,
      });
    }

    if (this.ambientTimer) clearInterval(this.ambientTimer);
    let step = 0;
    this.ambientTimer = setInterval(() => {
      step++;
      for (const v of this.ambientVehicles) {
        if (step % 40 === 0) {
          v.dLat = -v.dLat;
          v.dLng = -v.dLng;
        }
        v.lat += v.dLat;
        v.lng += v.dLng;
        v.marker.setLatLng([v.lat, v.lng]);
      }
    }, 500);
  }

  private renderRouteAndPins(shouldFit: boolean): void {
    this.routeLayer.clearLayers();
    this.pinLayer.clearLayers();

    if (this.approachPoints.length > 1) {
      L.polyline(
        this.approachPoints.map((p) => [p.lat, p.lng] as L.LatLngTuple),
        { color: '#d97706', weight: 4, dashArray: '8 8', opacity: 0.9 }
      ).addTo(this.routeLayer);
    }

    if (this.routePoints.length > 1) {
      const latLngs = this.routePoints.map((p) => [p.lat, p.lng] as L.LatLngTuple);
      L.polyline(latLngs, {
        color: this.theme === 'dark' ? '#10b981' : '#0f172a',
        weight: 8,
        opacity: 0.2,
      }).addTo(this.routeLayer);

      L.polyline(latLngs, {
        color: this.theme === 'dark' ? '#10b981' : '#059669',
        weight: 4.5,
        opacity: 0.95,
      }).addTo(this.routeLayer);
    }

    if (this.pickupPoint) {
      const pickupIcon = L.divIcon({
        className: 'rf-pin-wrapper',
        html: `<div class="rf-pin pickup"><span class="rf-pin-pulse"></span><span class="rf-pin-core"></span></div>`,
        iconSize: [20, 20],
        iconAnchor: [10, 10],
      });
      L.marker([this.pickupPoint.lat, this.pickupPoint.lng], { icon: pickupIcon })
        .bindTooltip(`Pickup · ${this.pickupLabel}`, { permanent: true, direction: 'top', offset: [0, -12], className: 'rf-map-label pickup-label' })
        .addTo(this.pinLayer);
    }

    if (this.dropoffPoint) {
      const dropIcon = L.divIcon({
        className: 'rf-pin-wrapper',
        html: `<div class="rf-pin dropoff"><span class="rf-pin-square"></span></div>`,
        iconSize: [18, 18],
        iconAnchor: [9, 9],
      });
      L.marker([this.dropoffPoint.lat, this.dropoffPoint.lng], { icon: dropIcon })
        .bindTooltip(`Drop · ${this.dropoffLabel}`, { permanent: true, direction: 'top', offset: [0, -12], className: 'rf-map-label drop-label' })
        .addTo(this.pinLayer);
    }

    const sig = `${this.pickupPoint?.lat},${this.pickupPoint?.lng}-${this.dropoffPoint?.lat},${this.dropoffPoint?.lng}-${this.routePoints.length}`;
    if (shouldFit && sig !== this.lastRouteSignature) {
      this.lastRouteSignature = sig;
      this.fitRoute();
    }
  }

  private renderActiveCar(): void {
    if (!this.map) return;
    if (!this.activeCar) {
      this.activeCarMarker?.remove();
      this.activeCarMarker = null;
      return;
    }

    const html = `<div class="rf-active-car" style="transform: rotate(${this.activeCar.headingDeg}deg)"></div>`;
    const icon = L.divIcon({
      className: 'rf-active-car-wrap',
      html,
      iconSize: [26, 26],
      iconAnchor: [13, 13],
    });

    if (!this.activeCarMarker) {
      this.activeCarMarker = L.marker([this.activeCar.lat, this.activeCar.lng], {
        icon,
        zIndexOffset: 900,
      }).addTo(this.map);
    } else {
      this.activeCarMarker.setLatLng([this.activeCar.lat, this.activeCar.lng]);
      this.activeCarMarker.setIcon(icon);
    }
  }

  private collectFocusLatLngs(): L.LatLngTuple[] {
    const out: L.LatLngTuple[] = [];
    for (const p of this.routePoints) out.push([p.lat, p.lng]);
    if (this.pickupPoint) out.push([this.pickupPoint.lat, this.pickupPoint.lng]);
    if (this.dropoffPoint) out.push([this.dropoffPoint.lat, this.dropoffPoint.lng]);
    return out;
  }
}
