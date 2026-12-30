# Store transfers as one record

A transfer between two registered accounts appears in both accounts' statements. We store it as one record that references both accounts and holds separate booking and value dates for sender and recipient, so it cannot be counted twice or as income or expense. The alternative, two linked transactions, would map more directly to the statements, but every report would have to exclude or pair them. The cost of our choice is that an import must match a statement row against an existing transfer and fill in the missing side.
