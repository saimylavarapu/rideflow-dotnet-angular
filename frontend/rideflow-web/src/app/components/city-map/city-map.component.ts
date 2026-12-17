import {
  AfterViewInit,
  Component,
  ElementRef,
  EventEmitter,
  Input,
  OnChanges,
  OnDestroy,
  Output,
  ViewChild,
} from '@angular/core';
import {
  ActiveCarPosition,
  GeoFeature,
  Landmark,
  MapPoint,
  PickTarget,
  RoadEdge,
} from '../../models/rideflow.models';

interface AmbientCar {
  fromId: string;
  toId: string;
  t: number;
  dir: number;
  speed: number;
}

@Component({
  selector: 'app-city-map',
  standalone: true,
  template: `
    <section class="map-stage" aria-label="Interactive Bengaluru map">
      <canvas
        #mapCanvas
        class="city-canvas"
        aria-label="Interactive city street map"
        (mousemove)="onMouseMove($event)"
        (mouseleave)="hoveredId = null"
        (click)="onCanvasClick($event)"
      ></canvas>

      @if (pickTarget) {
        <div class="map-banner" role="status">
          <span>Click any landmark on the map to set {{ pickTarget === 'pickup' ? 'Pickup' : 'Drop-off' }}</span>
          <button type="button" class="mini-btn" (click)="cancelPick.emit()">Done</button>
        </div>
      }

      <div class="map-controls">
        <button type="button" class="map-ctrl-btn" aria-label="Zoom in" (click)="adjustZoom(0.15)">+</button>
        <button type="button" class="map-ctrl-btn" aria-label="Zoom out" (click)="adjustZoom(-0.15)">−</button>
        <button type="button" class="map-ctrl-btn" aria-label="Reset map view" (click)="resetZoom()">⌖</button>
      </div>

      <div class="map-legend">
        <span><i class="legend-dot pickup"></i> Pickup</span>
        <span><i class="legend-dot dropoff"></i> Drop-off</span>
        <span><i class="legend-dot car"></i> Nearby Drivers</span>
      </div>
    </section>
  `,
})
export class CityMapComponent implements AfterViewInit, OnChanges, OnDestroy {
  @ViewChild('mapCanvas', { static: true }) canvasRef!: ElementRef<HTMLCanvasElement>;

  @Input() landmarks: Landmark[] = [];
  @Input() roads: RoadEdge[] = [];
  @Input() features: GeoFeature[] = [];
  @Input() pickupId = 'indiranagar';
  @Input() dropoffId = 'koramangala';
  @Input() routePoints: MapPoint[] = [];
  @Input() approachPoints: MapPoint[] = [];
  @Input() activeCar: ActiveCarPosition | null = null;
  @Input() pickTarget: PickTarget = null;
  @Input() theme: 'light' | 'dark' = 'light';

  @Output() landmarkClicked = new EventEmitter<string>();
  @Output() cancelPick = new EventEmitter<void>();

  hoveredId: string | null = null;

  private ctx: CanvasRenderingContext2D | null = null;
  private width = 640;
  private height = 520;
  private zoom = 1;
  private pulse = 0;
  private rafId: number | null = null;
  private resizeObserver: ResizeObserver | null = null;
  private ambientCars: AmbientCar[] = [];

  ngAfterViewInit(): void {
    const canvas = this.canvasRef.nativeElement;
    this.ctx = canvas.getContext('2d');
    this.initAmbientCars();
    this.resize();

    if (typeof ResizeObserver !== 'undefined' && canvas.parentElement) {
      this.resizeObserver = new ResizeObserver(() => this.resize());
      this.resizeObserver.observe(canvas.parentElement);
    }

    const loop = () => {
      this.pulse = (this.pulse + 0.03) % (Math.PI * 2);
      for (const car of this.ambientCars) {
        car.t += car.speed * car.dir;
        if (car.t >= 1) {
          car.t = 1;
          car.dir = -1;
        } else if (car.t <= 0) {
          car.t = 0;
          car.dir = 1;
        }
      }
      this.draw();
      this.rafId = requestAnimationFrame(loop);
    };
    this.rafId = requestAnimationFrame(loop);
  }

  ngOnChanges(): void {
    if (this.roads.length && !this.ambientCars.length) {
      this.initAmbientCars();
    }
  }

  ngOnDestroy(): void {
    if (this.rafId !== null) cancelAnimationFrame(this.rafId);
    this.resizeObserver?.disconnect();
  }

  adjustZoom(delta: number): void {
    this.zoom = Math.max(0.85, Math.min(1.45, Number((this.zoom + delta).toFixed(2))));
  }

  resetZoom(): void {
    this.zoom = 1;
  }

  onMouseMove(event: MouseEvent): void {
    const pt = this.clientToMap(event.clientX, event.clientY);
    const hit = this.findNearestLandmark(pt.x, pt.y, 38);
    this.hoveredId = hit ? hit.id : null;
    this.canvasRef.nativeElement.style.cursor = hit
      ? 'pointer'
      : this.pickTarget
        ? 'crosshair'
        : 'default';
  }

  onCanvasClick(event: MouseEvent): void {
    const pt = this.clientToMap(event.clientX, event.clientY);
    const hit = this.findNearestLandmark(pt.x, pt.y, 46);
    if (hit) {
      this.landmarkClicked.emit(hit.id);
    }
  }

  private initAmbientCars(): void {
    this.ambientCars = this.roads.slice(0, 7).map((edge, idx) => ({
      fromId: edge.fromId,
      toId: edge.toId,
      t: (idx * 0.17) % 1,
      dir: idx % 2 === 0 ? 1 : -1,
      speed: 0.0007 + (idx % 3) * 0.00025,
    }));
  }

  private resize(): void {
    const canvas = this.canvasRef.nativeElement;
    const parent = canvas.parentElement;
    if (!parent || !this.ctx) return;

    const rect = parent.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    this.width = Math.max(300, rect.width);
    this.height = Math.max(280, rect.height);
    canvas.width = Math.round(this.width * dpr);
    canvas.height = Math.round(this.height * dpr);
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  private getTransform(): { scale: number; offsetX: number; offsetY: number } {
    const pad = 28;
    const base = Math.min((this.width - pad * 2) / 1000, (this.height - pad * 2) / 720);
    const scale = base * this.zoom;
    return {
      scale,
      offsetX: (this.width - 1000 * scale) / 2,
      offsetY: (this.height - 720 * scale) / 2,
    };
  }

  private mapToScreen(x: number, y: number): MapPoint {
    const { scale, offsetX, offsetY } = this.getTransform();
    return { x: offsetX + x * scale, y: offsetY + y * scale };
  }

  private clientToMap(clientX: number, clientY: number): MapPoint {
    const rect = this.canvasRef.nativeElement.getBoundingClientRect();
    const { scale, offsetX, offsetY } = this.getTransform();
    return {
      x: (clientX - rect.left - offsetX) / scale,
      y: (clientY - rect.top - offsetY) / scale,
    };
  }

  private findLandmark(id: string): Landmark | undefined {
    return this.landmarks.find((l) => l.id === id);
  }

  private findNearestLandmark(mx: number, my: number, radius: number): Landmark | null {
    let best: Landmark | null = null;
    let minD = radius;
    for (const lm of this.landmarks) {
      const d = Math.hypot(lm.x - mx, lm.y - my);
      if (d < minD) {
        minD = d;
        best = lm;
      }
    }
    return best;
  }

  private draw(): void {
    const ctx = this.ctx;
    if (!ctx) return;
    const isDark = this.theme === 'dark';
    const p = isDark
      ? {
          bg: '#11161c',
          block: '#181f27',
          roadOuter: '#252f3a',
          roadInner: '#1e2731',
          park: '#153126',
          parkStroke: '#1f4d3b',
          lake: '#132a3e',
          lakeStroke: '#1d4466',
          routeMain: '#10b981',
          routeGlow: 'rgba(16, 185, 129, 0.28)',
          approach: '#f59e0b',
          nodeBg: '#1e2731',
          nodeBorder: '#475569',
          labelBg: 'rgba(17, 22, 28, 0.90)',
          labelText: '#e2e8f0',
          pickup: '#10b981',
          dropoff: '#f8fafc',
          dropoffText: '#0f172a',
          ambientCar: '#94a3b8',
          activeCar: '#ffffff',
          activeCarAccent: '#10b981',
        }
      : {
          bg: '#eef2f5',
          block: '#e3e9ee',
          roadOuter: '#ffffff',
          roadInner: '#cbd5e1',
          park: '#d5f0e1',
          parkStroke: '#a7e0c2',
          lake: '#cde6f8',
          lakeStroke: '#9bcbee',
          routeMain: '#0f172a',
          routeGlow: 'rgba(15, 23, 42, 0.14)',
          approach: '#059669',
          nodeBg: '#ffffff',
          nodeBorder: '#94a3b8',
          labelBg: 'rgba(255, 255, 255, 0.94)',
          labelText: '#0f172a',
          pickup: '#059669',
          dropoff: '#0f172a',
          dropoffText: '#ffffff',
          ambientCar: '#475569',
          activeCar: '#0f172a',
          activeCarAccent: '#10b981',
        };

    const { scale } = this.getTransform();

    ctx.fillStyle = p.bg;
    ctx.fillRect(0, 0, this.width, this.height);

    // Urban blocks
    ctx.fillStyle = p.block;
    for (let gx = 40; gx < 1000; gx += 95) {
      for (let gy = 40; gy < 720; gy += 88) {
        const s = this.mapToScreen(gx, gy);
        ctx.beginPath();
        ctx.roundRect(s.x, s.y, 58 * scale, 48 * scale, 6 * scale);
        ctx.fill();
      }
    }

    // Parks & Lakes
    for (const feat of this.features) {
      const c = this.mapToScreen(feat.x, feat.y);
      ctx.beginPath();
      ctx.ellipse(c.x, c.y, feat.rx * scale, feat.ry * scale, 0, 0, Math.PI * 2);
      ctx.fillStyle = feat.type === 'park' ? p.park : p.lake;
      ctx.fill();
      ctx.strokeStyle = feat.type === 'park' ? p.parkStroke : p.lakeStroke;
      ctx.lineWidth = 1.2;
      ctx.stroke();
    }

    // Roads
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    for (const road of this.roads) {
      const a = this.findLandmark(road.fromId);
      const b = this.findLandmark(road.toId);
      if (!a || !b) continue;
      const sa = this.mapToScreen(a.x, a.y);
      const sb = this.mapToScreen(b.x, b.y);

      ctx.beginPath();
      ctx.moveTo(sa.x, sa.y);
      ctx.lineTo(sb.x, sb.y);
      ctx.strokeStyle = p.roadInner;
      ctx.lineWidth = Math.max(4, 9 * scale);
      ctx.stroke();

      ctx.beginPath();
      ctx.moveTo(sa.x, sa.y);
      ctx.lineTo(sb.x, sb.y);
      ctx.strokeStyle = p.roadOuter;
      ctx.lineWidth = Math.max(2.5, 6 * scale);
      ctx.stroke();
    }

    // Approach path
    if (this.approachPoints.length > 1) {
      ctx.save();
      ctx.beginPath();
      this.approachPoints.forEach((pt, idx) => {
        const s = this.mapToScreen(pt.x, pt.y);
        if (idx === 0) ctx.moveTo(s.x, s.y);
        else ctx.lineTo(s.x, s.y);
      });
      ctx.strokeStyle = p.approach;
      ctx.lineWidth = Math.max(3, 5 * scale);
      ctx.setLineDash([8, 6]);
      ctx.stroke();
      ctx.restore();
    }

    // Selected trip route
    if (this.routePoints.length > 1) {
      ctx.save();
      ctx.beginPath();
      this.routePoints.forEach((pt, idx) => {
        const s = this.mapToScreen(pt.x, pt.y);
        if (idx === 0) ctx.moveTo(s.x, s.y);
        else ctx.lineTo(s.x, s.y);
      });
      ctx.strokeStyle = p.routeGlow;
      ctx.lineWidth = Math.max(10, 14 * scale);
      ctx.stroke();

      ctx.strokeStyle = p.routeMain;
      ctx.lineWidth = Math.max(3.5, 5.5 * scale);
      ctx.stroke();
      ctx.restore();
    }

    // Ambient cruising cars
    for (const car of this.ambientCars) {
      const a = this.findLandmark(car.fromId);
      const b = this.findLandmark(car.toId);
      if (!a || !b) continue;
      const x = a.x + (b.x - a.x) * car.t;
      const y = a.y + (b.y - a.y) * car.t;
      const baseAngle = Math.atan2(b.y - a.y, b.x - a.x);
      const s = this.mapToScreen(x, y);
      this.drawVehicle(ctx, s.x, s.y, car.dir === 1 ? baseAngle : baseAngle + Math.PI, p.ambientCar, false, p.activeCarAccent);
    }

    // Landmark nodes & labels
    for (const lm of this.landmarks) {
      const s = this.mapToScreen(lm.x, lm.y);
      const isPickup = lm.id === this.pickupId;
      const isDropoff = lm.id === this.dropoffId;
      const isHover = lm.id === this.hoveredId;

      if (isPickup) {
        ctx.beginPath();
        ctx.arc(s.x, s.y, 11 + Math.sin(this.pulse) * 5, 0, Math.PI * 2);
        ctx.fillStyle = 'rgba(16, 185, 129, 0.25)';
        ctx.fill();

        ctx.beginPath();
        ctx.arc(s.x, s.y, 8, 0, Math.PI * 2);
        ctx.fillStyle = p.pickup;
        ctx.fill();
        ctx.lineWidth = 2.5;
        ctx.strokeStyle = '#ffffff';
        ctx.stroke();
      } else if (isDropoff) {
        ctx.fillStyle = p.dropoff;
        ctx.strokeStyle = p.pickup;
        ctx.lineWidth = 2;
        ctx.beginPath();
        ctx.roundRect(s.x - 8, s.y - 8, 16, 16, 4);
        ctx.fill();
        ctx.stroke();
      } else {
        ctx.beginPath();
        ctx.arc(s.x, s.y, isHover ? 6.5 : 4.5, 0, Math.PI * 2);
        ctx.fillStyle = p.nodeBg;
        ctx.fill();
        ctx.strokeStyle = isHover ? p.pickup : p.nodeBorder;
        ctx.lineWidth = isHover ? 2.5 : 1.8;
        ctx.stroke();
      }

      if (isPickup || isDropoff || isHover || this.width > 540) {
        const label = isPickup ? `Pickup · ${lm.name}` : isDropoff ? `Drop · ${lm.name}` : lm.name;
        ctx.font = `${isPickup || isDropoff ? '600' : '500'} 12px Inter, system-ui, sans-serif`;
        const boxW = ctx.measureText(label).width + 14;
        const boxH = 22;
        const bx = Math.max(8, Math.min(this.width - boxW - 8, s.x - boxW / 2));
        const by = Math.max(8, s.y - 30);

        ctx.fillStyle = isPickup ? p.pickup : isDropoff ? p.dropoff : p.labelBg;
        ctx.beginPath();
        ctx.roundRect(bx, by, boxW, boxH, 6);
        ctx.fill();

        ctx.fillStyle = isPickup ? '#ffffff' : isDropoff ? p.dropoffText : p.labelText;
        ctx.textAlign = 'center';
        ctx.textBaseline = 'middle';
        ctx.fillText(label, bx + boxW / 2, by + boxH / 2 + 0.5);
      }
    }

    // Active assigned driver
    if (this.activeCar) {
      const s = this.mapToScreen(this.activeCar.x, this.activeCar.y);
      ctx.beginPath();
      ctx.arc(s.x, s.y, 16 + Math.sin(this.pulse * 1.5) * 4, 0, Math.PI * 2);
      ctx.fillStyle = 'rgba(16, 185, 129, 0.25)';
      ctx.fill();
      this.drawVehicle(ctx, s.x, s.y, this.activeCar.angle, p.activeCar, true, p.activeCarAccent);
    }
  }

  private drawVehicle(
    ctx: CanvasRenderingContext2D,
    x: number,
    y: number,
    angle: number,
    color: string,
    primary: boolean,
    accent: string
  ): void {
    ctx.save();
    ctx.translate(x, y);
    ctx.rotate(angle);
    const w = primary ? 22 : 13;
    const h = primary ? 12 : 7;
    ctx.fillStyle = color;
    ctx.beginPath();
    ctx.roundRect(-w / 2, -h / 2, w, h, 4);
    ctx.fill();
    if (primary) {
      ctx.strokeStyle = accent;
      ctx.lineWidth = 2;
      ctx.stroke();
      ctx.fillStyle = accent;
      ctx.beginPath();
      ctx.roundRect(w * 0.08, -h * 0.34, w * 0.24, h * 0.68, 2);
      ctx.fill();
    }
    ctx.restore();
  }
}
