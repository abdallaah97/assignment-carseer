import { ComponentFixture, TestBed } from '@angular/core/testing';
import { FormControl, Validators } from '@angular/forms';
import { MODEL_YEAR_RANGE } from '../../../../core/models/vehicle.model';
import { YearInput } from './year-input';

function yearControl(value: number | null) {
  return new FormControl<number | null>(value, {
    validators: [Validators.min(MODEL_YEAR_RANGE.min), Validators.max(MODEL_YEAR_RANGE.max)],
  });
}

describe('YearInput', () => {
  let fixture: ComponentFixture<YearInput>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [YearInput] }).compileComponents();
    fixture = TestBed.createComponent(YearInput);
  });

  it('shows a validation message once an out-of-range year is entered and touched', () => {
    const control = yearControl(1500);
    control.markAsTouched();
    fixture.componentRef.setInput('control', control);
    fixture.detectChanges();

    const error = fixture.nativeElement.querySelector('.field-error');
    expect(error?.textContent).toContain('Enter a year between');
  });

  it('shows no validation message for a valid year', () => {
    fixture.componentRef.setInput('control', yearControl(2015));
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.field-error')).toBeNull();
  });

  it('offers a clear button only while the field holds a value', () => {
    fixture.componentRef.setInput('control', yearControl(null));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.clear-button')).toBeNull();

    fixture.componentRef.setInput('control', yearControl(2015));
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelector('.clear-button')).not.toBeNull();
  });

  it('hides the clear button while the field is disabled', () => {
    const control = yearControl(2015);
    control.disable();
    fixture.componentRef.setInput('control', control);
    fixture.detectChanges();

    expect(fixture.nativeElement.querySelector('.clear-button')).toBeNull();
  });

  it('empties the control and drops the range error when cleared', () => {
    const control = yearControl(1500);
    control.markAsTouched();
    fixture.componentRef.setInput('control', control);
    fixture.detectChanges();

    fixture.nativeElement.querySelector('.clear-button').click();
    fixture.detectChanges();

    expect(control.value).toBeNull();
    expect(control.touched).toBe(false);
    expect(fixture.nativeElement.querySelector('.field-error')).toBeNull();
    expect(fixture.nativeElement.querySelector('.clear-button')).toBeNull();
  });

  it('keeps focus in the field after clearing', () => {
    fixture.componentRef.setInput('control', yearControl(2015));
    fixture.detectChanges();

    fixture.nativeElement.querySelector('.clear-button').click();
    fixture.detectChanges();

    expect(document.activeElement).toBe(fixture.nativeElement.querySelector('#year-input'));
  });
});
