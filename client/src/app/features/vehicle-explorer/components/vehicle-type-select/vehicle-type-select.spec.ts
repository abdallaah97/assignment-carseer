import { ComponentFixture, TestBed } from '@angular/core/testing';
import { VehicleTypeSelect } from './vehicle-type-select';

describe('VehicleTypeSelect', () => {
  let fixture: ComponentFixture<VehicleTypeSelect>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [VehicleTypeSelect] }).compileComponents();
    fixture = TestBed.createComponent(VehicleTypeSelect);
  });

  it('is disabled until a valid year has been entered', () => {
    fixture.componentRef.setInput('disabled', true);
    fixture.detectChanges();

    expect(fixture.componentInstance.control.disabled).toBe(true);
  });

  it('is enabled once its prerequisites are satisfied', () => {
    fixture.componentRef.setInput('disabled', false);
    fixture.detectChanges();

    expect(fixture.componentInstance.control.disabled).toBe(false);
  });

  it('emits null when the selection is cleared so the models list resets', () => {
    fixture.componentRef.setInput('selectedName', 'Truck');
    fixture.detectChanges();

    const emitted: (string | null)[] = [];
    fixture.componentInstance.selectionChange.subscribe((value) => emitted.push(value));

    fixture.componentInstance.control.setValue(null);

    expect(emitted).toEqual([null]);
  });

  it('does not emit while syncing the selection pushed down from the parent', () => {
    const emitted: (string | null)[] = [];
    fixture.componentInstance.selectionChange.subscribe((value) => emitted.push(value));

    fixture.componentRef.setInput('selectedName', 'Truck');
    fixture.detectChanges();

    expect(emitted).toEqual([]);
    expect(fixture.componentInstance.control.value).toBe('Truck');
  });
});
