#!/usr/bin/env python3
"""Escenario de demostración del SGCP (Sprint 6).

Carga, a través de la API y con sus mismas reglas, un negocio pequeño listo
para mostrar en cinco minutos lo que el sistema hace solo:

  - stock en cámara y un producto sin stock («por producir»)
  - ventas directas al contado y a crédito, con pago inicial y garantía
  - un cliente frecuente al que el próximo pedido le descuenta la fidelidad
  - un crédito que vence a los 2 minutos: aparece en los recordatorios de
    WhatsApp, bloquea un nuevo crédito y permite ejecutar la garantía
  - un pedido a medias que se puede «entregar solo con lo reservado»
  - una cuenta por cada rol, todas con la misma clave

Uso (con la API levantada, por ejemplo con docker compose):
    SGCP_CLAVE_ADMIN=... python3 scripts/escenario-demostracion.py

Variables de entorno:
    SGCP_CLAVE_ADMIN   obligatoria. La clave de la cuenta admin
    SGCP_API           opcional. Por omisión http://127.0.0.1:5081/api/v1
    SGCP_USUARIO       opcional. Por omisión admin
    SGCP_CLAVE_DEMO    opcional. Clave de las cuentas de demostración.
                       Por omisión Demo-Sgcp-2026!

Se ejecuta una sola vez sobre una base nueva: si ya encuentra los productos
DEMO-*, se detiene sin tocar nada. Requiere Python 3.8 o posterior y no usa
paquetes externos.

Para la demostración, la regla de fidelidad queda en 0 meses y 3 pedidos
anteriores (5 %). En producción conviene volver a 6 meses y 5 pedidos desde
la web (Clientes › Fidelidad) o con PUT /fidelidad.
"""
import json
import os
import sys
import urllib.error
import urllib.request
from datetime import datetime, timedelta, timezone

API = os.environ.get("SGCP_API", "http://127.0.0.1:5081/api/v1").rstrip("/") + "/"
USUARIO = os.environ.get("SGCP_USUARIO", "admin")
CLAVE = os.environ.get("SGCP_CLAVE_ADMIN")
CLAVE_DEMO = os.environ.get("SGCP_CLAVE_DEMO", "Demo-Sgcp-2026!")

# La API suele estar en la misma máquina: no se pasa por ningún proxy del sistema.
abridor = urllib.request.build_opener(urllib.request.ProxyHandler({}))
token = ""


def llamar(metodo, ruta, cuerpo=None):
    datos = None if cuerpo is None else json.dumps(cuerpo).encode("utf-8")
    pedido = urllib.request.Request(API + ruta, data=datos, method=metodo)
    pedido.add_header("Content-Type", "application/json")
    if token:
        pedido.add_header("Authorization", "Bearer " + token)
    try:
        with abridor.open(pedido, timeout=60) as r:
            texto = r.read().decode("utf-8")
            return json.loads(texto) if texto else {}
    except urllib.error.HTTPError as e:
        detalle = e.read().decode("utf-8", "replace")
        sys.exit(f"\nFalló {metodo} {ruta}: {e.code} {detalle}")
    except urllib.error.URLError as e:
        sys.exit(f"\nNo se pudo conectar con {API}: {e.reason}. ¿Está levantada la API?")


def utc(delta):
    return (datetime.now(timezone.utc) + delta).strftime("%Y-%m-%dT%H:%M:%S.%fZ")


def paso(texto):
    print("·", texto)


def main():
    global token
    if not CLAVE:
        sys.exit("Define SGCP_CLAVE_ADMIN con la clave de la cuenta admin.")
    token = llamar("POST", "auth/login", {"login": USUARIO, "clave": CLAVE})["token"]

    existentes = llamar("GET", "productos?tamanoPagina=100")
    filas = existentes.get("elementos", existentes) if isinstance(existentes, dict) else existentes
    if any(str(p.get("codigo", "")).startswith("DEMO-") for p in filas):
        sys.exit("La base ya tiene el escenario de demostración (productos DEMO-*). No se cargó nada.")

    paso("Regla de fidelidad para la demostración: 3 pedidos anteriores, 5 %")
    llamar("PUT", "fidelidad", {"activa": True, "mesesAntiguedad": 0, "pedidosMinimos": 3, "porcentaje": 5})

    paso("Cuentas de demostración, una por rol")
    roles = {r["nombre"]: r["id"] for r in llamar("GET", "roles")}
    cuentas = [("Vendedora de turno", "ventas.demo", "VENTAS"), ("Encargada de finanzas", "finanzas.demo", "FINANZAS"),
               ("Encargado de almacén", "almacen.demo", "ALMACEN"), ("Encargado de producción", "produccion.demo", "PRODUCCION"),
               ("Repartidor", "reparto.demo", "ENTREGA")]
    for nombre, login, rol in cuentas:
        llamar("POST", "usuarios", {"nombre": nombre, "login": login, "correo": login + "@sgcp.local", "telefono": "70000000",
                                    "clave": CLAVE_DEMO, "roles": [roles[rol]]})

    paso("Cámara, catálogo y precios")
    camara = llamar("POST", "camaras", {"codigo": "DEMO-CAM", "nombre": "Cámara principal", "tipo": "REFRIGERACION",
                                        "capacidadKg": 2000, "temperaturaMinima": 0, "temperaturaMaxima": 4})["id"]
    clasificacion = llamar("POST", "clasificaciones", {"codigo": "DEMO-CF", "nombre": "Carne fresca de cerdo",
                                                       "familia": "CARNE_FRESCA", "descripcion": "Escenario de demostración"})["id"]
    derivados = llamar("POST", "clasificaciones", {"codigo": "DEMO-DE", "nombre": "Derivados y embutidos",
                                                    "familia": "DERIVADO", "descripcion": "Escenario de demostración"})["id"]
    productos = {}
    # El stock mínimo deja la pierna agotada y el lomo bajo el mínimo: el tablero y «Stock bajo» lo muestran.
    # Los productos sin stock salen «a pedido» en la tienda pública.
    for codigo, nombre, unidad, costo, precio, minimo, grupo, descripcion in [
            ("DEMO-COS", "Costilla de cerdo", "kg", 30, 45, 20, clasificacion, "Costilla con su carne, ideal para la parrilla o al horno."),
            ("DEMO-LOM", "Lomo de cerdo", "kg", 40, 60, 15, clasificacion, "Corte magro y tierno, para milanesas, medallones o al horno."),
            ("DEMO-PIE", "Pierna de cerdo", "kg", 26, 38, 10, clasificacion, "Pieza entera o trozada, para horneados y fiestas."),
            ("DEMO-CHO", "Chorizo parrillero", "unidad", 3.5, 6, 50, derivados, "Chorizo artesanal de cerdo, condimentado en casa."),
            ("DEMO-CHU", "Chuleta de cerdo", "kg", 32, 48, None, clasificacion, "Chuletas con hueso, cortadas a pedido del grosor que quieras."),
            ("DEMO-CHI", "Chicharrón", "kg", 38, 55, None, derivados, "Chicharrón dorado, listo para servir o recalentar."),
            ("DEMO-JAM", "Jamón cocido", "kg", 48, 70, None, derivados, "Jamón de pierna cocido, en pieza o laminado."),
            ("DEMO-MAN", "Manteca de cerdo", "unidad", 9, 15, None, derivados, "Manteca pura en pote de 1 kg, para frituras y masas.")]:
        pid = llamar("POST", "productos", {"codigo": codigo, "nombre": nombre, "presentacion": "Pieza" if unidad == "kg" else "Unidad",
                                           "unidadVenta": unidad, "descripcion": descripcion, "clasificacionProductoId": grupo,
                                           "stockMinimo": minimo})["id"]
        llamar("POST", f"productos/{pid}/precios", {"costoReferencia": costo, "precioVenta": precio, "vigenteDesde": utc(timedelta(days=-1))})
        productos[codigo] = pid

    paso("Stock en cámara: costilla 40 kg (dos lotes), lomo 12 kg, chorizo 150 u; pierna sin stock")
    for n, (codigo, cantidad, dias) in enumerate([("DEMO-COS", 25, 4), ("DEMO-COS", 15, 9), ("DEMO-LOM", 12, 6), ("DEMO-CHO", 150, 20)], 1):
        producto = productos[codigo]
        lote = llamar("POST", "lotes/externos", {"productoId": producto, "codigo": f"DEMO-L{n}", "referencia": f"Guía {n:03d}",
                                                 "procedencia": "Granja proveedora", "fechaProduccion": utc(timedelta(days=-1)),
                                                 "vencimiento": utc(timedelta(days=dias))})["id"]
        unidad = "unidad" if codigo == "DEMO-CHO" else "kg"
        pesaje = ({"loteId": lote, "unidad": unidad, "cantidad": cantidad, "observacion": "Recepción del proveedor"} if unidad == "unidad"
                  else {"loteId": lote, "pesoBruto": cantidad, "tara": 0, "unidad": unidad, "observacion": "Recepción del proveedor"})
        llamar("POST", "entradas-inventario", {"pesajeId": llamar("POST", "pesajes", pesaje)["id"], "camaraId": camara})

    paso("Clientes")
    clientes = {}
    for nombre, tipo, telefono in [("Restaurante Don Cerdo", "Restaurante", "70011111"), ("Pensión La Casera", "Pensión", "70022222"),
                                   ("Snack El Paraíso", "Snack", "70033333"), ("Carnicería Central", "Carnicería", "70044444")]:
        clientes[nombre] = llamar("POST", "clientes", {"nombre": nombre, "tipo": tipo, "telefono": telefono, "direccion": "Santa Cruz de la Sierra",
                                                       "identificacionFiscal": "", "tipoDocumento": "SIN_ESPECIFICAR",
                                                       "condicionHabitual": "CONTADO", "observaciones": "Escenario de demostración"})["id"]

    def venta(cliente, lineas, modalidad="CONTADO", pago=None, garantia=None, vence=None):
        return llamar("POST", "ventas-rapidas", {"clienteId": clientes[cliente], "modalidad": modalidad, "pago": pago, "garantia": garantia,
                                                 "vencimiento": vence, "lineas": [{"productoId": productos[p], "cantidad": c} for p, c in lineas]})

    paso("Restaurante Don Cerdo: tres ventas directas pagadas (su cuarto pedido lleva 5 % de fidelidad)")
    for costilla, chorizo in [(3, 10), (2, 12), (4, 8)]:
        v = venta("Restaurante Don Cerdo", [("DEMO-COS", costilla), ("DEMO-CHO", chorizo)])
        llamar("POST", "pagos", {"clienteId": clientes["Restaurante Don Cerdo"], "comprobante": "DEMO-" + v["pedido"], "importe": v["total"],
                                 "fecha": utc(timedelta(minutes=-1)), "medio": "QR", "aplicaciones": aplicaciones(v["pedidoId"])})

    paso("Pensión La Casera: 6 kg de lomo a crédito (7 días), paga Bs 60 y deja un cheque de garantía")
    venta("Pensión La Casera", [("DEMO-LOM", 6)], "CREDITO_ACORDADO", {"importe": 60, "medio": "Efectivo"},
          {"tipo": "CHEQUE", "importe": 100, "descripcion": "Cheque Banco Unión", "referencia": "CH-1001"}, utc(timedelta(days=7)))

    paso("Snack El Paraíso: crédito que vence en 2 minutos, con depósito de garantía")
    venta("Snack El Paraíso", [("DEMO-COS", 4), ("DEMO-CHO", 20)], "CREDITO_ACORDADO", None,
          {"tipo": "DEPOSITO", "importe": 90, "descripcion": "Depósito en efectivo"}, utc(timedelta(minutes=2)))

    paso("Carnicería Central: costilla y pierna; la pierna no tiene stock y queda «por producir»")
    pendiente = venta("Carnicería Central", [("DEMO-COS", 5), ("DEMO-PIE", 10)])

    print()
    print("Escenario cargado. Qué mostrar:")
    print(f"  1. Por producir: el pedido {pendiente['pedido']} espera 10 kg de pierna; registra su producción o «Entregar solo lo reservado».")
    print("  2. Venta directa para Restaurante Don Cerdo: el cuarto pedido sale con «Descuento por fidelización (5 %)».")
    print("  3. En 2 minutos, el crédito de Snack El Paraíso vence: sale en «Recordatorios de cobro» con su enlace de WhatsApp,")
    print("     no se le puede dar otro crédito y su depósito de garantía se puede ejecutar.")
    print("  4. Entrega un pedido: la nota de venta sale sola.")
    print()
    print("Cuentas (clave «" + CLAVE_DEMO + "»): " + ", ".join(login for _, login, _ in cuentas))


def aplicaciones(pedido_id):
    """Reparte el pago entre los cargos con saldo del pedido."""
    cargos = llamar("GET", f"cargos?pedidoId={pedido_id}&tamanoPagina=100")["elementos"]
    return [{"cargoId": c["id"], "importe": c["importe"]} for c in cargos if not c.get("anulado") and c["importe"] > 0]


if __name__ == "__main__":
    main()
