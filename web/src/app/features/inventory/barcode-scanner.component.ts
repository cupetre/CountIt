import { afterNextRender, Component, DestroyRef, ElementRef, inject, output, signal, viewChild } from '@angular/core';

/** Reads product barcodes with the camera. Everything happens on the phone. */
@Component({
  selector: 'app-barcode-scanner',
  template: `
    <div class="view" [hidden]="problem()">
      <video #video muted playsinline></video>
      <span class="aim"></span>
    </div>
    <p [class.error]="problem()" role="status">{{ problem() || 'Hold the barcode inside the frame.' }}</p>
  `,
  styles: `
    .view { position: relative; overflow: hidden; border-radius: 0.75rem; background: #000; aspect-ratio: 4 / 3; }
    .view[hidden] { display: none; }
    video { width: 100%; height: 100%; object-fit: cover; }
    .aim { position: absolute; inset: 30% 12%; border: 3px solid #fff; border-radius: 0.5rem; }
    p { margin: 0.5rem 0 0; }
  `,
})
export class BarcodeScannerComponent {
  private readonly video = viewChild.required<ElementRef<HTMLVideoElement>>('video');
  readonly found = output<string>();
  protected readonly problem = signal('');
  private stream?: MediaStream;
  private closed = false;

  constructor() {
    afterNextRender(() => void this.start());
    inject(DestroyRef).onDestroy(() => {
      this.closed = true;
      this.stopCamera();
    });
  }

  private async start(): Promise<void> {
    if (!navigator.mediaDevices?.getUserMedia) {
      this.problem.set("This browser can't use the camera here. Type the name instead.");
      return;
    }
    try {
      this.stream = await navigator.mediaDevices.getUserMedia({
        video: { facingMode: 'environment', width: { ideal: 1280 }, height: { ideal: 960 } },
      });
      if (this.closed) return this.stopCamera();
      const video = this.video().nativeElement;
      video.srcObject = this.stream;
      await video.play();
      await this.watch(video);
    } catch (e) {
      if (this.closed) return;
      const denied = e instanceof DOMException && e.name === 'NotAllowedError';
      this.problem.set(
        denied ? 'Allow the camera in your browser settings, or type the name instead.' : "The camera didn't start. Type the name instead.",
      );
    }
  }

  private async watch(video: HTMLVideoElement): Promise<void> {
    // Loaded only when someone scans. The reader itself is served by us, not by a CDN.
    const { BarcodeDetector, prepareZXingModule } = await import('barcode-detector/ponyfill');
    prepareZXingModule({ overrides: { locateFile: (path: string) => `/${path}` } });
    const detector = new BarcodeDetector({ formats: ['ean_13', 'ean_8', 'upc_a', 'upc_e'] });
    while (!this.closed) {
      const [code] = await detector.detect(video);
      if (code && !this.closed) {
        navigator.vibrate?.(60);
        this.found.emit(code.rawValue);
        return;
      }
      await new Promise((r) => setTimeout(r, 120));
    }
  }

  private stopCamera(): void {
    this.stream?.getTracks().forEach((t) => t.stop());
  }
}
