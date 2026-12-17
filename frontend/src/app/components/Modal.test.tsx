import { useState } from "react";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { Modal } from "./Modal";

describe("Modal", () => {
  it("mantiene el foco dentro y lo devuelve al cerrar", async () => {
    const user = userEvent.setup();
    function Example() {
      const [open, setOpen] = useState(false);
      return (
        <>
          <button onClick={() => setOpen(true)}>Abrir</button>
          {open && (
            <Modal title="Formulario" onClose={() => setOpen(false)}>
              <button>Guardar</button>
            </Modal>
          )}
        </>
      );
    }
    render(<Example />);
    const open = screen.getByRole("button", { name: "Abrir" });
    await user.click(open);
    const close = screen.getByRole("button", { name: "Cerrar" });
    const save = screen.getByRole("button", { name: "Guardar" });
    expect(close).toHaveFocus();
    await user.tab({ shift: true });
    expect(save).toHaveFocus();
    await user.tab();
    expect(close).toHaveFocus();
    await user.keyboard("{Escape}");
    expect(open).toHaveFocus();
  });
});
