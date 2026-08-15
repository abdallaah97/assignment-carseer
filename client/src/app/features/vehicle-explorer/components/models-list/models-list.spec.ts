import { CdkVirtualScrollViewport } from '@angular/cdk/scrolling';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { VehicleModel } from '../../../../core/models/vehicle.model';
import { ModelsList } from './models-list';

async function settle(fixture: ComponentFixture<unknown>): Promise<void> {
  for (let i = 0; i < 5; i++) {
    await fixture.whenStable();
    fixture.detectChanges();
    await new Promise((resolve) => setTimeout(resolve));
  }
}

function stubClientRect(el: HTMLElement, width: number, height: number): void {
  Object.defineProperty(el, 'clientWidth', { configurable: true, value: width });
  Object.defineProperty(el, 'clientHeight', { configurable: true, value: height });
  Object.defineProperty(el, 'offsetWidth', { configurable: true, value: width });
  Object.defineProperty(el, 'offsetHeight', { configurable: true, value: height });
  el.getBoundingClientRect = () =>
    ({
      width,
      height,
      top: 0,
      left: 0,
      right: width,
      bottom: height,
      x: 0,
      y: 0,
      toJSON: () => {},
    }) as DOMRect;
}

function makeModels(count: number): VehicleModel[] {
  return Array.from({ length: count }, (_, i) => ({ id: i + 1, name: `Model ${i + 1}` }));
}

describe('ModelsList', () => {
  let fixture: ComponentFixture<ModelsList>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [ModelsList] }).compileComponents();
    fixture = TestBed.createComponent(ModelsList);
    stubClientRect(fixture.nativeElement, 848, 600);
  });

  it('shows a prompt before the query is ready', () => {
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.state-muted')?.textContent).toContain('Select a make');
    expect(fixture.nativeElement.querySelector('.model-card')).toBeNull();
  });

  it('shows the loading state', () => {
    fixture.componentRef.setInput('ready', true);
    fixture.componentRef.setInput('loading', true);
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.state')?.textContent).toContain('Loading models');
  });

  it('shows the error state and no cards', () => {
    fixture.componentRef.setInput('ready', true);
    fixture.componentRef.setInput('error', 'Something went wrong');
    fixture.componentRef.setInput('models', makeModels(5));
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.state-error')?.textContent).toContain('Something went wrong');
    expect(fixture.nativeElement.querySelector('.model-card')).toBeNull();
  });

  it('shows the empty state once ready with no models', () => {
    fixture.componentRef.setInput('ready', true);
    fixture.componentRef.setInput('models', []);
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.state-muted')?.textContent).toContain('No models found');
  });

  it('renders only a small, bounded subset of the DOM for a very large dataset', async () => {
    const models = makeModels(5000);
    fixture.componentRef.setInput('ready', true);
    fixture.componentRef.setInput('models', models);
    fixture.detectChanges();

    const viewport: HTMLElement = fixture.nativeElement.querySelector('cdk-virtual-scroll-viewport');
    stubClientRect(viewport, 848, 600);
    const viewportDirective = fixture.debugElement.query(By.directive(CdkVirtualScrollViewport))
      .componentInstance as CdkVirtualScrollViewport;
    viewportDirective.checkViewportSize();

    await settle(fixture);

    const renderedCards = fixture.nativeElement.querySelectorAll('.model-card');
    expect(renderedCards.length).toBeGreaterThan(0);
    expect(renderedCards.length).toBeLessThan(100);
  });

  it('renders correct, stably-tracked model content instead of placeholder rows', async () => {
    const models = makeModels(2000);
    fixture.componentRef.setInput('ready', true);
    fixture.componentRef.setInput('models', models);
    fixture.detectChanges();

    const viewport: HTMLElement = fixture.nativeElement.querySelector('cdk-virtual-scroll-viewport');
    stubClientRect(viewport, 848, 600);
    const viewportDirective = fixture.debugElement.query(By.directive(CdkVirtualScrollViewport))
      .componentInstance as CdkVirtualScrollViewport;
    viewportDirective.checkViewportSize();

    await settle(fixture);

    const renderedNames = Array.from(fixture.nativeElement.querySelectorAll('.model-card')).map(
      (el) => (el as HTMLElement).textContent?.trim(),
    );
    expect(renderedNames.length).toBeGreaterThan(0);
    expect(renderedNames[0]).toBe('Model 1');
    expect(new Set(renderedNames).size).toBe(renderedNames.length);
  });
});
