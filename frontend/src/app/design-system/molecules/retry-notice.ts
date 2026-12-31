import { Component, input, output } from '@angular/core';

@Component({
  selector: 'app-retry-notice',
  template: `<div class="note" role="alert">
    {{ message() }}
    <button class="btn ghost" type="button" (click)="retry.emit()">Réessayer</button>
  </div>`,
})
export class RetryNotice {
  message = input.required<string>();
  retry = output<void>();
}
