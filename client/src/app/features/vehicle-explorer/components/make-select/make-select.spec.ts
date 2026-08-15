import { ComponentFixture, TestBed } from '@angular/core/testing';
import { MakeSelect } from './make-select';

describe('MakeSelect', () => {
  let fixture: ComponentFixture<MakeSelect>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [MakeSelect] }).compileComponents();
    fixture = TestBed.createComponent(MakeSelect);
    fixture.componentRef.setInput('makes', [
      { id: 440, name: 'ASTON MARTIN' },
      { id: 448, name: 'TOYOTA' },
    ]);
    fixture.detectChanges();
  });

  it('emits the picked make', () => {
    const emitted: (number | null)[] = [];
    fixture.componentInstance.selectionChange.subscribe((value) => emitted.push(value));

    fixture.componentInstance.control.setValue(448);

    expect(emitted).toEqual([448]);
  });

  it('emits null when the selection is cleared so the parent can unwind', () => {
    fixture.componentRef.setInput('selectedId', 448);
    fixture.detectChanges();

    const emitted: (number | null)[] = [];
    fixture.componentInstance.selectionChange.subscribe((value) => emitted.push(value));

    fixture.componentInstance.control.setValue(null);

    expect(emitted).toEqual([null]);
  });

  it('does not emit while syncing the selection pushed down from the parent', () => {
    const emitted: (number | null)[] = [];
    fixture.componentInstance.selectionChange.subscribe((value) => emitted.push(value));

    fixture.componentRef.setInput('selectedId', 440);
    fixture.detectChanges();

    expect(emitted).toEqual([]);
    expect(fixture.componentInstance.control.value).toBe(440);
  });
});
