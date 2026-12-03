import { Injectable } from '@angular/core';

/** Reads the text in a picture on this device. Free, and the picture goes nowhere for it. */
@Injectable({ providedIn: 'root' })
export class TextReader {
  /** The text, or null when this device can't read it. Never fails, because it is only a help. */
  async read(file: File): Promise<string | null> {
    if (!file.type.startsWith('image/') || typeof Worker === 'undefined') return null;
    try {
      const { createWorker, PSM } = await import('tesseract.js');
      const folder = new URL('/ocr', location.origin).href;
      const worker = await createWorker('slv', 1, { workerPath: `${folder}/worker.min.js`, corePath: folder, langPath: folder });
      try {
        await worker.setParameters({ tessedit_pageseg_mode: PSM.SINGLE_COLUMN, preserve_interword_spaces: '1' });
        return (await worker.recognize(file)).data.text;
      } finally {
        await worker.terminate();
      }
    } catch (e) {
      console.warn('Reading the text failed', e);
      return null;
    }
  }
}
