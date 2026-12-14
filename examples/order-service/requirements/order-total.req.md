# Order total

## req~order-total~1

WHEN an order is created from its lines, THE SYSTEM SHALL set the order total to the sum of unit price times quantity over all lines.

Domain: 0 to 20 lines; unit price 0.00 to 10,000.00 in steps of 0.01; quantity 1 to 100.
Examples: no lines gives 0.00; one line of 2.50 × 4 gives 10.00; lines 1.00 × 1 and 3.00 × 2 give 7.00.
Status: approved
Needs: property
