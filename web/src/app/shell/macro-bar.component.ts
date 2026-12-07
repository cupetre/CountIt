import { Component, computed, input } from '@angular/core';

/** How much of a daily target is eaten, as a bar. */
@Component({
  selector: 'app-macro-bar',
  template: `
    <div class="label"><span>{{ label() }}</span><span>{{ round(eaten()) }} / {{ target() }} {{ unit() }}</span></div>
    <div class="track" role="progressbar" [attr.aria-label]="label()" [attr.aria-valuenow]="round(eaten())"
         aria-valuemin="0" [attr.aria-valuemax]="target()">
      <div class="fill" [class.over]="eaten() > target() * 1.05" [style.width.%]="percent()"></div>
    </div>
  `,
  styles: `
    :host { display: block; }
    .label { display: flex; justify-content: space-between; font-size: 0.9375rem; margin-bottom: 0.375rem;
             font-variant-numeric: tabular-nums; }
    .label span:first-child { font-weight: 600; }
    .track { height: 0.625rem; border-radius: 999px; background: var(--mat-sys-surface-container-highest); overflow: hidden; }
    .fill { height: 100%; border-radius: inherit; background: var(--mat-sys-primary); transition: width 0.3s; }
    .fill.over { background: var(--soon); }
  `,
})
export class MacroBarComponent {
  readonly label = input.required<string>();
  readonly eaten = input.required<number>();
  readonly target = input.required<number>();
  readonly unit = input('g');
  protected readonly percent = computed(() => Math.min(100, (this.eaten() / Math.max(1, this.target())) * 100));
  protected readonly round = Math.round;
}
