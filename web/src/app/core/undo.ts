import { inject, Injectable } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { Api, ConsumeResult, ConsumptionKind } from './api/api';

/** After eating or throwing something out, offers to take it back for a few seconds. */
@Injectable({ providedIn: 'root' })
export class Undo {
  private readonly api = inject(Api);
  private readonly snackBar = inject(MatSnackBar);

  offer(name: string, kind: ConsumptionKind, result: ConsumeResult, afterUndo: () => void): void {
    const done = kind === 'Wasted' ? 'thrown out' : 'eaten';
    this.snackBar
      .open(`${name} ${done}`, 'Undo', { duration: 8000 })
      .onAction()
      .subscribe(async () => {
        await this.api.undoEaten(result.eventId);
        afterUndo();
      });
  }
}
